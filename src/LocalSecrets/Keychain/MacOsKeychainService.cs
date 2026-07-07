using System.Diagnostics;

namespace LocalSecrets.Keychain;

/// <summary>
/// Stores and retrieves the master encryption key using macOS Keychain via the <c>security</c> CLI.
/// Falls back to a file-based key store (~/.local-secrets/.master-key) if keychain is unavailable.
/// </summary>
public sealed class MacOsKeychainService
{
    private const string ServiceName = "local-secrets-master";
    private const string Account = "local-secrets";

    private readonly string _masterKeyPath;

    /// <summary>
    /// Initializes the keychain service.
    /// </summary>
    /// <param name="secretsDir">Path to the ~/.local-secrets directory.</param>
    public MacOsKeychainService(string secretsDir)
    {
        _masterKeyPath = Path.Combine(secretsDir, Protocol.SecretFileFormat.MasterKeyFileName);
    }

    /// <summary>
    /// Save the master encryption key. Tries macOS Keychain first,
    /// falls back to a chmod-600 file.
    /// </summary>
    public void SaveMasterKey(byte[] key)
    {
        var base64Key = Convert.ToBase64String(key);

        var args = $"add-generic-password -s {Escape(ServiceName)} -a {Escape(Account)} -w {Escape(base64Key)} -U";

        if (TryRunSecurity(args))
        {
            return;
        }

        // Fallback: file-based storage
        File.WriteAllText(_masterKeyPath, base64Key);
        TryChmod(_masterKeyPath, "600");
    }

    /// <summary>
    /// Load the master encryption key. Tries macOS Keychain first,
    /// falls back to the file-based key store.
    /// Returns null if no key has been created yet.
    /// </summary>
    public byte[]? LoadMasterKey()
    {
        // Try Keychain first
        var result = RunSecurityAndGetOutput(
            $"find-generic-password -s {Escape(ServiceName)} -a {Escape(Account)} -w");

        if (result is not null)
        {
            return Convert.FromBase64String(result);
        }

        // Fallback: file-based storage
        if (File.Exists(_masterKeyPath))
        {
            var base64 = File.ReadAllText(_masterKeyPath).Trim();
            if (!string.IsNullOrEmpty(base64))
                return Convert.FromBase64String(base64);
        }

        return null;
    }

    /// <summary>
    /// Check whether a master key exists.
    /// </summary>
    public bool MasterKeyExists()
    {
        return LoadMasterKey() is not null;
    }

    /// <summary>
    /// Delete the master key from both Keychain and file storage.
    /// </summary>
    public void DeleteMasterKey()
    {
        TryRunSecurity($"delete-generic-password -s {Escape(ServiceName)} -a {Escape(Account)}");

        if (File.Exists(_masterKeyPath))
            File.Delete(_masterKeyPath);
    }

    private static string? RunSecurityAndGetOutput(string arguments)
    {
        try
        {
            using var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = "/usr/bin/security",
                    Arguments = arguments,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                }
            };

            process.Start();
            var output = process.StandardOutput.ReadToEnd().Trim();
            process.WaitForExit(milliseconds: 5000);

            return process.ExitCode == 0 && !string.IsNullOrEmpty(output) ? output : null;
        }
        catch
        {
            return null;
        }
    }

    private static bool TryRunSecurity(string arguments)
    {
        try
        {
            using var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = "/usr/bin/security",
                    Arguments = arguments,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                }
            };

            process.Start();
            process.WaitForExit(milliseconds: 5000);
            return process.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }

    private static string Escape(string value) => value.Replace("\"", "\\\"");

    private static void TryChmod(string path, string mode)
    {
        try
        {
            using var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = "/bin/chmod",
                    Arguments = $"{mode} {path}",
                    UseShellExecute = false,
                    CreateNoWindow = true
                }
            };
            process.Start();
            process.WaitForExit(milliseconds: 2000);
        }
        catch
        {
            // Best effort — the file is in the user's home directory anyway
        }
    }
}
