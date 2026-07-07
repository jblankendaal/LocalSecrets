using System.Text.Json;
using LocalSecrets.Encryption;
using LocalSecrets.Protocol;

namespace LocalSecrets;

/// <summary>
/// Manages reading and writing encrypted secrets files to disk.
/// </summary>
public sealed class SecretFileStore
{
    private readonly string _secretsDir;
    private readonly EncryptionService _encryption;

    /// <summary>
    /// Creates a new SecretFileStore.
    /// </summary>
    /// <param name="secretsDir">Path to ~/.local-secrets directory.</param>
    public SecretFileStore(string secretsDir)
    {
        _secretsDir = secretsDir;
        _encryption = new EncryptionService();
    }

    /// <summary>
    /// Get the path to the secrets directory.
    /// </summary>
    public static string DefaultSecretsDirectory
    {
        get
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return Path.Combine(home, ".local-secrets");
        }
    }

    /// <summary>
    /// Get the directory for a specific project.
    /// </summary>
    public string GetProjectDirectory(string projectId)
    {
        return Path.Combine(_secretsDir, SanitizeProjectId(projectId));
    }

    /// <summary>
    /// Save secrets for a project (encrypted).
    /// </summary>
    public void SaveSecrets(string projectId, Dictionary<string, string> secrets, byte[] masterKey)
    {
        var projectDir = GetProjectDirectory(projectId);
        Directory.CreateDirectory(projectDir);

        // Atomically write the encrypted secrets
        var secretsPath = Path.Combine(projectDir, "secrets" + SecretFileFormat.SecretsFileExtension);
        var tempPath = secretsPath + ".tmp";

        var json = JsonSerializer.Serialize(secrets);
        var payload = _encryption.Encrypt(json, masterKey);
        var serialized = _encryption.Serialize(payload);

        File.WriteAllText(tempPath, serialized);
        File.Move(tempPath, secretsPath, overwrite: true);

        // Update config
        SaveConfig(projectId, secrets);
    }

    /// <summary>
    /// Load and decrypt secrets for a project.
    /// Returns the secrets dictionary, or null if the project doesn't exist.
    /// </summary>
    public Dictionary<string, string>? LoadSecrets(string projectId, byte[] masterKey)
    {
        var secretsPath = Path.Combine(GetProjectDirectory(projectId), "secrets" + SecretFileFormat.SecretsFileExtension);

        if (!File.Exists(secretsPath))
            return null;

        var serialized = File.ReadAllText(secretsPath);
        var payload = _encryption.Deserialize(serialized);
        var json = _encryption.Decrypt(payload, masterKey);

        return JsonSerializer.Deserialize<Dictionary<string, string>>(json)
            ?? new Dictionary<string, string>();
    }

    /// <summary>
    /// Check if a project exists.
    /// </summary>
    public bool ProjectExists(string projectId)
    {
        var secretsPath = Path.Combine(GetProjectDirectory(projectId), "secrets" + SecretFileFormat.SecretsFileExtension);
        return File.Exists(secretsPath);
    }

    /// <summary>
    /// Get the project config (key names, timestamps).
    /// Returns null if the project doesn't exist.
    /// </summary>
    public ProjectConfig? GetConfig(string projectId)
    {
        var configPath = Path.Combine(GetProjectDirectory(projectId), SecretFileFormat.ConfigFileName);

        if (!File.Exists(configPath))
            return null;

        var json = File.ReadAllText(configPath);
        return JsonSerializer.Deserialize<ProjectConfig>(json);
    }

    /// <summary>
    /// List all project identifiers in the secrets directory.
    /// </summary>
    public IEnumerable<string> ListProjects()
    {
        if (!Directory.Exists(_secretsDir))
            return [];

        return Directory.EnumerateDirectories(_secretsDir)
            .Select(d => Path.GetFileName(d))
            .Where(name => name != null && !name.StartsWith('.'))
            .Cast<string>();
    }

    /// <summary>
    /// Delete a project and all its secrets.
    /// </summary>
    public void DeleteProject(string projectId)
    {
        var projectDir = GetProjectDirectory(projectId);
        if (Directory.Exists(projectDir))
            Directory.Delete(projectDir, recursive: true);
    }

    private void SaveConfig(string projectId, Dictionary<string, string> secrets)
    {
        var configPath = Path.Combine(GetProjectDirectory(projectId), SecretFileFormat.ConfigFileName);
        var existing = GetConfig(projectId);

        var config = new ProjectConfig
        {
            CreatedAt = existing?.CreatedAt ?? DateTimeOffset.UtcNow,
            ModifiedAt = DateTimeOffset.UtcNow,
            Keys = secrets.Keys.OrderBy(k => k).ToList()
        };

        var json = JsonSerializer.Serialize(config, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(configPath, json);
    }

    private static string SanitizeProjectId(string projectId)
    {
        // Replace directory-invalid characters
        var invalid = Path.GetInvalidFileNameChars();
        var sanitized = string.Join("_", projectId.Split(invalid, StringSplitOptions.RemoveEmptyEntries));
        return sanitized.Trim();
    }
}
