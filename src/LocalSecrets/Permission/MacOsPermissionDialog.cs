using System.Collections.Concurrent;
using System.Diagnostics;

namespace LocalSecrets.Permission;

/// <summary>
/// Shows an OS-native permission dialog via <c>osascript display dialog</c> on macOS.
/// AI coding agents cannot interact with GUI dialogs, making this the security boundary.
/// </summary>
public sealed class MacOsPermissionDialog
{
    /// <summary>Cache of granted permissions for the current process lifetime.</summary>
    private static readonly ConcurrentDictionary<string, bool> PermissionCache = new();

    /// <summary>
    /// Request permission to read secrets for the given project.
    /// Shows a macOS dialog with Deny/Allow buttons. Default is Deny.
    /// Returns true if the user clicked Allow.
    /// </summary>
    /// <param name="projectName">The project identifier being accessed.</param>
    /// <param name="appName">The name of the requesting application (shown in the dialog).</param>
    /// <param name="timeout">Maximum time to wait for user response.</param>
    /// <returns>True if permission was granted.</returns>
    public bool RequestPermission(string projectName, string appName, TimeSpan? timeout = null)
    {
        var cacheKey = $"{projectName}|{appName}";

        // Check process-lifetime cache first
        if (PermissionCache.TryGetValue(cacheKey, out var cached))
            return cached;

        var actualTimeout = timeout ?? TimeSpan.FromSeconds(30);
        var granted = ShowDialog(projectName, appName, actualTimeout);

        // Cache the result for this process lifetime
        if (granted)
            PermissionCache[cacheKey] = true;

        return granted;
    }

    /// <summary>
    /// Check if permission has already been granted in this process without showing a dialog.
    /// </summary>
    public bool IsPermissionGranted(string projectName, string appName)
    {
        return PermissionCache.TryGetValue($"{projectName}|{appName}", out var granted) && granted;
    }

    /// <summary>
    /// Clear the in-memory permission cache.
    /// </summary>
    public static void ClearCache()
    {
        PermissionCache.Clear();
    }

    private static bool ShowDialog(string projectName, string appName, TimeSpan timeout)
    {
        var message = $"\"{appName}\" wants to read secrets for project \"{projectName}\".";
        var script = BuildDialogScript(message);

        // Write the script to a temp file to avoid shell escaping issues with -e
        var scriptPath = Path.GetTempFileName();
        File.WriteAllText(scriptPath, script);

        try
        {
            using var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = "/usr/bin/osascript",
                    Arguments = scriptPath,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                }
            };

            process.Start();

            // Read stdout and stderr BEFORE WaitForExit to avoid deadlocks
            var stdout = process.StandardOutput.ReadToEnd();
            var stderr = process.StandardError.ReadToEnd();

            var completed = process.WaitForExit((int)timeout.TotalMilliseconds + 2000);
            if (!completed)
            {
                process.Kill(entireProcessTree: true);
                Console.Error.WriteLine("LocalSecrets: permission dialog timed out.");
                return false;
            }

            if (process.ExitCode != 0)
            {
                Console.Error.WriteLine($"LocalSecrets: osascript failed (exit {process.ExitCode}): {stderr.Trim()}");
                return false;
            }

            var output = stdout.Trim();
            var granted = output.Equals("Allow", StringComparison.OrdinalIgnoreCase)
                       || output.Contains("Allow", StringComparison.OrdinalIgnoreCase);

            return granted;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"LocalSecrets: failed to show permission dialog — {ex.Message}");
            return false;
        }
        finally
        {
            try { File.Delete(scriptPath); } catch { /* best effort */ }
        }
    }

    private static string BuildDialogScript(string message)
    {
        // Single-line AppleScript — line breaks are not allowed without ¬ continuation.
        return $"display dialog {EscapedForAppleScript(message)} " +
               "buttons {\"Deny\", \"Allow\"} " +
               "default button \"Deny\" " +
               "with title \"Local Secrets\" " +
               "with icon caution";
    }

    /// <summary>Wrap a string for AppleScript with escaped double-quotes.</summary>
    private static string EscapedForAppleScript(string text)
    {
        // Escape backslashes and double-quotes, then wrap in double-quotes
        var escaped = text.Replace("\\", "\\\\").Replace("\"", "\\\"");
        return $"\"{escaped}\"";
    }
}
