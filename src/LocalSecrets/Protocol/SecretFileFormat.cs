namespace LocalSecrets.Protocol;

/// <summary>
/// On-disk format for encrypted secrets files.
/// </summary>
public static class SecretFileFormat
{
    /// <summary>Current version of the file format.</summary>
    public const int Version = 1;

    /// <summary>AES-256-GCM nonce size in bytes.</summary>
    public const int NonceSize = 12;

    /// <summary>AES-256-GCM authentication tag size in bytes.</summary>
    public const int TagSize = 16;

    /// <summary>Salt size for PBKDF2 key derivation in bytes.</summary>
    public const int SaltSize = 16;

    /// <summary>Number of PBKDF2 iterations.</summary>
    public const int Pbkdf2Iterations = 600_000;

    /// <summary>Extension for encrypted secrets files.</summary>
    public const string SecretsFileExtension = ".enc";

    /// <summary>Extension for project config files.</summary>
    public const string ConfigFileExtension = ".json";

    /// <summary>Name of the config file.</summary>
    public const string ConfigFileName = "config.json";

    /// <summary>Name of the master key file (file-based fallback).</summary>
    public const string MasterKeyFileName = ".master-key";
}

/// <summary>
/// Metadata stored alongside encrypted secrets.
/// </summary>
public sealed class ProjectConfig
{
    /// <summary>When the project was first created.</summary>
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>When the project secrets were last modified.</summary>
    public DateTimeOffset ModifiedAt { get; set; }

    /// <summary>List of top-level key names stored in this project.</summary>
    public List<string> Keys { get; set; } = [];
}

/// <summary>
/// The encrypted payload written to disk (serialized as base64 JSON).
/// </summary>
public sealed class EncryptedPayload
{
    /// <summary>File format version number.</summary>
    public int Version { get; set; }

    /// <summary>AES-256-GCM nonce (12 bytes).</summary>
    public byte[] Nonce { get; set; } = [];

    /// <summary>PBKDF2 salt (16 bytes).</summary>
    public byte[] Salt { get; set; } = [];

    /// <summary>Encrypted ciphertext.</summary>
    public byte[] Ciphertext { get; set; } = [];

    /// <summary>AES-256-GCM authentication tag (16 bytes).</summary>
    public byte[] Tag { get; set; } = [];
}
