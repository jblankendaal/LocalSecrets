using System.Security.Cryptography;
using LocalSecrets.Protocol;

namespace LocalSecrets.Encryption;

/// <summary>
/// AES-256-GCM encryption/decryption for secrets files.
/// </summary>
public sealed class EncryptionService
{
    /// <summary>
    /// Generate a cryptographically random 256-bit key for AES-256-GCM.
    /// </summary>
    public static byte[] GenerateKey()
    {
        var key = new byte[32]; // 256 bits
        RandomNumberGenerator.Fill(key);
        return key;
    }

    /// <summary>
    /// Encrypt plaintext JSON using AES-256-GCM with a random nonce and PBKDF2-derived key.
    /// Returns the complete payload ready for serialization to disk.
    /// </summary>
    public EncryptedPayload Encrypt(string plaintext, byte[] masterKey)
    {
        var salt = new byte[SecretFileFormat.SaltSize];
        RandomNumberGenerator.Fill(salt);

        var derivedKey = DeriveKey(masterKey, salt);

        var nonce = new byte[SecretFileFormat.NonceSize];
        RandomNumberGenerator.Fill(nonce);

        var plaintextBytes = System.Text.Encoding.UTF8.GetBytes(plaintext);
        var ciphertext = new byte[plaintextBytes.Length];
        var tag = new byte[SecretFileFormat.TagSize];

        using var aes = new AesGcm(derivedKey, SecretFileFormat.TagSize);
        aes.Encrypt(nonce, plaintextBytes, ciphertext, tag);

        return new EncryptedPayload
        {
            Version = SecretFileFormat.Version,
            Nonce = nonce,
            Salt = salt,
            Ciphertext = ciphertext,
            Tag = tag
        };
    }

    /// <summary>
    /// Decrypt an encrypted payload back to plaintext JSON.
    /// Throws <see cref="CryptographicException"/> if the payload has been tampered with.
    /// </summary>
    public string Decrypt(EncryptedPayload payload, byte[] masterKey)
    {
        if (payload.Version != SecretFileFormat.Version)
            throw new InvalidOperationException($"Unsupported file format version: {payload.Version}");

        var derivedKey = DeriveKey(masterKey, payload.Salt);

        var plaintextBytes = new byte[payload.Ciphertext.Length];

        using var aes = new AesGcm(derivedKey, SecretFileFormat.TagSize);
        aes.Decrypt(payload.Nonce, payload.Ciphertext, payload.Tag, plaintextBytes);

        return System.Text.Encoding.UTF8.GetString(plaintextBytes);
    }

    /// <summary>
    /// Serialize an EncryptedPayload to a base64-encoded JSON string for writing to disk.
    /// </summary>
    public string Serialize(EncryptedPayload payload)
    {
        var dto = new EncryptedPayloadDto
        {
            Version = payload.Version,
            Nonce = Convert.ToBase64String(payload.Nonce),
            Salt = Convert.ToBase64String(payload.Salt),
            Ciphertext = Convert.ToBase64String(payload.Ciphertext),
            Tag = Convert.ToBase64String(payload.Tag)
        };
        return System.Text.Json.JsonSerializer.Serialize(dto);
    }

    /// <summary>
    /// Deserialize a base64-encoded JSON string back to an EncryptedPayload.
    /// </summary>
    public EncryptedPayload Deserialize(string json)
    {
        var dto = System.Text.Json.JsonSerializer.Deserialize<EncryptedPayloadDto>(json)
            ?? throw new FormatException("Failed to deserialize encrypted payload.");

        return new EncryptedPayload
        {
            Version = dto.Version,
            Nonce = Convert.FromBase64String(dto.Nonce),
            Salt = Convert.FromBase64String(dto.Salt),
            Ciphertext = Convert.FromBase64String(dto.Ciphertext),
            Tag = Convert.FromBase64String(dto.Tag)
        };
    }

    private static byte[] DeriveKey(byte[] masterKey, byte[] salt)
    {
        return Rfc2898DeriveBytes.Pbkdf2(
            masterKey,
            salt,
            SecretFileFormat.Pbkdf2Iterations,
            HashAlgorithmName.SHA256,
            outputLength: 32); // 256-bit AES key
    }

    private sealed class EncryptedPayloadDto
    {
        public int Version { get; set; }
        public string Nonce { get; set; } = string.Empty;
        public string Salt { get; set; } = string.Empty;
        public string Ciphertext { get; set; } = string.Empty;
        public string Tag { get; set; } = string.Empty;
    }
}
