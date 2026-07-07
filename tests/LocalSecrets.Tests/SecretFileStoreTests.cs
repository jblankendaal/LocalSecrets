using System.Text.Json;
using LocalSecrets.Encryption;
using LocalSecrets.Protocol;

namespace LocalSecrets.Tests;

public sealed class SecretFileStoreTests : IDisposable
{
    private readonly string _tempDir;
    private readonly SecretFileStore _store;
    private readonly byte[] _masterKey;

    public SecretFileStoreTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"local-secrets-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
        _store = new SecretFileStore(_tempDir);
        _masterKey = EncryptionService.GenerateKey();
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, recursive: true);
    }

    [Fact]
    public void SaveAndLoadSecrets_RoundTrip_PreservesAllData()
    {
        var projectId = "test-project";
        var secrets = new Dictionary<string, string>
        {
            ["ApiKey"] = "sk-abc123",
            ["DbPassword"] = "s3cr3t!"
        };

        _store.SaveSecrets(projectId, secrets, _masterKey);
        var loaded = _store.LoadSecrets(projectId, _masterKey);

        Assert.NotNull(loaded);
        Assert.Equal(2, loaded!.Count);
        Assert.Equal("sk-abc123", loaded["ApiKey"]);
        Assert.Equal("s3cr3t!", loaded["DbPassword"]);
    }

    [Fact]
    public void LoadSecrets_NonExistentProject_ReturnsNull()
    {
        var loaded = _store.LoadSecrets("non-existent", _masterKey);
        Assert.Null(loaded);
    }

    [Fact]
    public void ProjectExists_AfterSave_ReturnsTrue()
    {
        Assert.False(_store.ProjectExists("my-project"));

        _store.SaveSecrets("my-project", new Dictionary<string, string> { ["K"] = "V" }, _masterKey);
        Assert.True(_store.ProjectExists("my-project"));
    }

    [Fact]
    public void GetConfig_ReturnsCorrectMetadata()
    {
        var projectId = "config-test";
        var secrets = new Dictionary<string, string>
        {
            ["Key1"] = "val1",
            ["Key2"] = "val2",
            ["Key3"] = "val3"
        };

        _store.SaveSecrets(projectId, secrets, _masterKey);

        var config = _store.GetConfig(projectId);
        Assert.NotNull(config);
        Assert.Equal(3, config!.Keys.Count);
        Assert.Contains("Key1", config.Keys);
        Assert.Contains("Key2", config.Keys);
        Assert.Contains("Key3", config.Keys);
        Assert.True(config.CreatedAt <= config.ModifiedAt);
    }

    [Fact]
    public void ListProjects_ReturnsAllProjects()
    {
        _store.SaveSecrets("project-a", new Dictionary<string, string> { ["K"] = "V" }, _masterKey);
        _store.SaveSecrets("project-b", new Dictionary<string, string> { ["K"] = "V" }, _masterKey);

        var projects = _store.ListProjects().ToList();

        Assert.Contains("project-a", projects);
        Assert.Contains("project-b", projects);
    }

    [Fact]
    public void ListProjects_EmptyDirectory_ReturnsEmpty()
    {
        var projects = _store.ListProjects();
        Assert.Empty(projects);
    }

    [Fact]
    public void DeleteProject_RemovesAllFiles()
    {
        var projectId = "to-delete";
        _store.SaveSecrets(projectId, new Dictionary<string, string> { ["K"] = "V" }, _masterKey);
        Assert.True(_store.ProjectExists(projectId));

        _store.DeleteProject(projectId);

        Assert.False(_store.ProjectExists(projectId));
        Assert.Null(_store.GetConfig(projectId));
    }

    [Fact]
    public void SaveSecrets_UpdatesExistingKeys()
    {
        var projectId = "update-test";
        _store.SaveSecrets(projectId, new Dictionary<string, string> { ["K"] = "original" }, _masterKey);

        // Update
        _store.SaveSecrets(projectId, new Dictionary<string, string> { ["K"] = "updated" }, _masterKey);

        var loaded = _store.LoadSecrets(projectId, _masterKey);
        Assert.NotNull(loaded);
        Assert.Equal("updated", loaded!["K"]);
    }

    [Fact]
    public void SecretsFile_IsNotPlaintext()
    {
        var projectId = "encryption-check";
        _store.SaveSecrets(projectId, new Dictionary<string, string> { ["Secret"] = "super-secret" }, _masterKey);

        var projectDir = _store.GetProjectDirectory(projectId);
        var secretsPath = Path.Combine(projectDir, "secrets.enc");
        var rawContent = File.ReadAllText(secretsPath);

        // The file should not contain the plaintext secret
        Assert.DoesNotContain("super-secret", rawContent);
        // The file should be base64 JSON
        Assert.StartsWith("{", rawContent);
        Assert.Contains("\"Version\"", rawContent);
    }

    [Fact]
    public void SaveSecrets_AtomicWrite_DoesNotCorruptOnSecondSave()
    {
        var projectId = "atomic-test";
        var secrets1 = new Dictionary<string, string> { ["K"] = "value1" };
        var secrets2 = new Dictionary<string, string> { ["K"] = "value2", ["K2"] = "value3" };

        _store.SaveSecrets(projectId, secrets1, _masterKey);
        _store.SaveSecrets(projectId, secrets2, _masterKey);

        var loaded = _store.LoadSecrets(projectId, _masterKey);
        Assert.NotNull(loaded);
        Assert.Equal(2, loaded!.Count);
        Assert.Equal("value2", loaded["K"]);
        Assert.Equal("value3", loaded["K2"]);
    }
}
