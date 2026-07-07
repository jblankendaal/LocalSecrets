using System.Security.Cryptography;
using System.Text.Json;
using LocalSecrets.Encryption;
using LocalSecrets.Protocol;

namespace LocalSecrets.Tests;

public sealed class EncryptionServiceTests
{
    private readonly EncryptionService _service = new();

    [Fact]
    public void Encrypt_Decrypt_RoundTrip_ReturnsOriginalData()
    {
        // Arrange
        var masterKey = EncryptionService.GenerateKey();
        var original = JsonSerializer.Serialize(new Dictionary<string, string>
        {
            ["ApiKey"] = "sk-abc123",
            ["ConnectionString"] = "Server=localhost;Database=mydb;"
        });

        // Act
        var payload = _service.Encrypt(original, masterKey);
        var decrypted = _service.Decrypt(payload, masterKey);

        // Assert
        Assert.Equal(original, decrypted);
    }

    [Fact]
    public void Encrypt_Decrypt_RoundTrip_WithSerializeDeserialize()
    {
        // Arrange
        var masterKey = EncryptionService.GenerateKey();
        var original = JsonSerializer.Serialize(new Dictionary<string, string>
        {
            ["Secret"] = "my-secret-value"
        });

        // Act — full disk round-trip
        var payload = _service.Encrypt(original, masterKey);
        var serialized = _service.Serialize(payload);
        var deserialized = _service.Deserialize(serialized);
        var decrypted = _service.Decrypt(deserialized, masterKey);

        // Assert
        Assert.Equal(original, decrypted);
    }

    [Fact]
    public void Decrypt_WrongKey_ThrowsCryptographicException()
    {
        // Arrange
        var originalKey = EncryptionService.GenerateKey();
        var wrongKey = EncryptionService.GenerateKey();
        var payload = _service.Encrypt("test data", originalKey);

        // Act & Assert
        Assert.ThrowsAny<CryptographicException>(() => _service.Decrypt(payload, wrongKey));
    }

    [Fact]
    public void Decrypt_TamperedCiphertext_ThrowsCryptographicException()
    {
        // Arrange
        var masterKey = EncryptionService.GenerateKey();
        var payload = _service.Encrypt("test data", masterKey);

        // Tamper with the ciphertext
        payload.Ciphertext[0] ^= 0xFF;

        // Act & Assert
        Assert.ThrowsAny<CryptographicException>(() => _service.Decrypt(payload, masterKey));
    }

    [Fact]
    public void Decrypt_TamperedTag_ThrowsCryptographicException()
    {
        // Arrange
        var masterKey = EncryptionService.GenerateKey();
        var payload = _service.Encrypt("test data", masterKey);

        // Tamper with the auth tag
        payload.Tag[0] ^= 0xFF;

        // Act & Assert
        Assert.ThrowsAny<CryptographicException>(() => _service.Decrypt(payload, masterKey));
    }

    [Fact]
    public void Decrypt_UnsupportedVersion_ThrowsInvalidOperationException()
    {
        // Arrange
        var masterKey = EncryptionService.GenerateKey();
        var payload = _service.Encrypt("test data", masterKey);
        payload.Version = 99;

        // Act & Assert
        Assert.Throws<InvalidOperationException>(() => _service.Decrypt(payload, masterKey));
    }

    [Fact]
    public void GenerateKey_ProducesUnique32ByteKeys()
    {
        var keys = new HashSet<string>();

        for (var i = 0; i < 100; i++)
        {
            var key = EncryptionService.GenerateKey();
            Assert.Equal(32, key.Length); // 256 bits
            var base64 = Convert.ToBase64String(key);
            Assert.True(keys.Add(base64), "Key collision detected — keys should be unique");
        }
    }

    [Fact]
    public void Encrypt_SameInputDifferentOutputs()
    {
        // Each encryption should produce different nonces/salts
        var masterKey = EncryptionService.GenerateKey();
        var payload1 = _service.Encrypt("test", masterKey);
        var payload2 = _service.Encrypt("test", masterKey);

        var serialized1 = _service.Serialize(payload1);
        var serialized2 = _service.Serialize(payload2);

        Assert.NotEqual(serialized1, serialized2); // Different nonce each time
    }

    [Fact]
    public void Serialize_Deserialize_PreservesAllFields()
    {
        // Arrange
        var masterKey = EncryptionService.GenerateKey();
        var original = _service.Encrypt("test data", masterKey);

        // Act
        var serialized = _service.Serialize(original);
        var deserialized = _service.Deserialize(serialized);

        // Assert
        Assert.Equal(original.Version, deserialized.Version);
        Assert.Equal(original.Nonce, deserialized.Nonce);
        Assert.Equal(original.Salt, deserialized.Salt);
        Assert.Equal(original.Ciphertext, deserialized.Ciphertext);
        Assert.Equal(original.Tag, deserialized.Tag);
    }

    [Fact]
    public void Encrypt_EmptyString_Works()
    {
        var masterKey = EncryptionService.GenerateKey();
        var payload = _service.Encrypt("{}", masterKey);
        var decrypted = _service.Decrypt(payload, masterKey);
        Assert.Equal("{}", decrypted);
    }

    [Fact]
    public void Encrypt_LargePayload_Works()
    {
        var masterKey = EncryptionService.GenerateKey();
        var largeData = new string('x', 100_000);
        var json = JsonSerializer.Serialize(new { Data = largeData });

        var payload = _service.Encrypt(json, masterKey);
        var decrypted = _service.Decrypt(payload, masterKey);

        Assert.Equal(json, decrypted);
    }
}
