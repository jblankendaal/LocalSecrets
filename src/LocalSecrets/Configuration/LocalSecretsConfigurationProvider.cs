using Microsoft.Extensions.Configuration;
using LocalSecrets.Keychain;
using LocalSecrets.Permission;
using LocalSecrets.Project;

namespace LocalSecrets.Configuration;

/// <summary>
/// Loads secrets from the encrypted LocalSecrets store into the .NET configuration pipeline.
/// Shows an OS-native permission dialog before revealing secrets — AI coding agents can't bypass this.
/// </summary>
public sealed class LocalSecretsConfigurationProvider : ConfigurationProvider
{
    private readonly LocalSecretsOptions _options;

    /// <summary>
    /// Creates a new configuration provider.
    /// </summary>
    public LocalSecretsConfigurationProvider(LocalSecretsOptions options)
    {
        _options = options;
    }

    /// <inheritdoc />
    public override void Load()
    {
        var secretsDir = SecretFileStore.DefaultSecretsDirectory;

        // Resolve the project identifier
        string projectId;
        try
        {
            projectId = CsprojResolver.ResolveProjectId(_options.ProjectName, _options.ProjectPath);
        }
        catch (InvalidOperationException ex) when (_options.Optional)
        {
            // No .csproj found and no project name — log and skip
            System.Diagnostics.Debug.WriteLine($"LocalSecrets: {ex.Message}");
            return;
        }

        // Check if secrets exist for this project
        var fileStore = new SecretFileStore(secretsDir);
        if (!fileStore.ProjectExists(projectId))
        {
            if (!_options.Optional)
                throw new InvalidOperationException(
                    $"No LocalSecrets found for project '{projectId}'. " +
                    "Run 'dotnet local-secrets set' to add secrets.");

            return;
        }

        // Get master key
        var keychain = new MacOsKeychainService(secretsDir);
        var masterKey = keychain.LoadMasterKey();
        if (masterKey is null)
        {
            if (!_options.Optional)
                throw new InvalidOperationException(
                    "LocalSecrets has not been initialized. " +
                    "Run 'dotnet local-secrets init' first.");

            return;
        }

        // Show permission dialog (the security boundary)
        var appName = GetApplicationName();
        var dialog = new MacOsPermissionDialog();

        if (!dialog.RequestPermission(projectId, appName, _options.Timeout))
        {
            if (!_options.Optional)
                throw new UnauthorizedAccessException(
                    $"Permission denied to read LocalSecrets for project '{projectId}'.");

            return;
        }

        // Load and decrypt secrets
        Dictionary<string, string>? secrets;
        try
        {
            secrets = fileStore.LoadSecrets(projectId, masterKey);
        }
        catch (Exception ex)
        {
            if (!_options.Optional)
                throw new InvalidOperationException(
                    $"Failed to decrypt LocalSecrets for project '{projectId}'. " +
                    "The file may be corrupted or the master key may have changed.", ex);

            System.Diagnostics.Debug.WriteLine($"LocalSecrets: decryption failed — {ex.Message}");
            return;
        }

        if (secrets is null)
            return;

        // Populate configuration data — keys are stored as-is (no prefix),
        // matching how dotnet user-secrets works.
        var data = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, value) in secrets)
        {
            data[key] = value;
        }

        Data = data;
    }

    private static string GetApplicationName()
    {
        try
        {
            var entryAssembly = System.Reflection.Assembly.GetEntryAssembly();
            if (entryAssembly is not null)
            {
                var name = entryAssembly.GetName().Name;
                if (!string.IsNullOrEmpty(name))
                    return name;
            }
        }
        catch
        {
            // Fall through to process name
        }

        try
        {
            return System.Diagnostics.Process.GetCurrentProcess().ProcessName;
        }
        catch
        {
            return "Unknown Application";
        }
    }
}
