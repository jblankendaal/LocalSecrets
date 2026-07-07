using System.Xml.Linq;
using LocalSecrets.Project;

namespace LocalSecrets.Tests;

public sealed class CsprojResolverTests : IDisposable
{
    private readonly string _tempDir;

    public CsprojResolverTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"local-secrets-csproj-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, recursive: true);
    }

    [Fact]
    public void ExtractUserSecretsId_ValidCsproj_ReturnsGuid()
    {
        var csprojPath = CreateCsproj("a1b2c3d4-e5f6-7890-abcd-ef1234567890");

        var id = CsprojResolver.ExtractUserSecretsId(csprojPath);

        Assert.Equal("a1b2c3d4-e5f6-7890-abcd-ef1234567890", id);
    }

    [Fact]
    public void ExtractUserSecretsId_NoUserSecretsId_ReturnsNull()
    {
        var csprojPath = Path.Combine(_tempDir, "NoSecrets.csproj");
        var xml = @"<Project Sdk=""Microsoft.NET.Sdk"">
  <PropertyGroup>
    <TargetFramework>net8.0</TargetFramework>
  </PropertyGroup>
</Project>";
        File.WriteAllText(csprojPath, xml);

        var id = CsprojResolver.ExtractUserSecretsId(csprojPath);

        Assert.Null(id);
    }

    [Fact]
    public void ExtractUserSecretsId_NonExistentFile_ReturnsNull()
    {
        var id = CsprojResolver.ExtractUserSecretsId("/nonexistent/path/test.csproj");
        Assert.Null(id);
    }

    [Fact]
    public void FindCsproj_SingleFile_ReturnsPath()
    {
        CreateCsproj("guid-here", "TestProject.csproj");

        var path = CsprojResolver.FindCsproj(_tempDir);

        Assert.NotNull(path);
        Assert.EndsWith("TestProject.csproj", path);
    }

    [Fact]
    public void FindCsproj_EmptyDirectory_ReturnsNull()
    {
        var path = CsprojResolver.FindCsproj(_tempDir);
        Assert.Null(path);
    }

    [Fact]
    public void GenerateAndWriteUserSecretsId_CreatesNewGuid()
    {
        var csprojPath = Path.Combine(_tempDir, "NewProject.csproj");
        var xml = @"<Project Sdk=""Microsoft.NET.Sdk"">
  <PropertyGroup>
    <TargetFramework>net8.0</TargetFramework>
  </PropertyGroup>
</Project>";
        File.WriteAllText(csprojPath, xml);

        var id = CsprojResolver.GenerateAndWriteUserSecretsId(csprojPath);

        // Should be a valid GUID
        Assert.True(Guid.TryParse(id, out _));

        // Should be persisted in the file
        var extractedId = CsprojResolver.ExtractUserSecretsId(csprojPath);
        Assert.Equal(id, extractedId);
    }

    [Fact]
    public void GenerateAndWriteUserSecretsId_UpdatesExistingId()
    {
        var csprojPath = CreateCsproj("old-guid-here");

        var newId = CsprojResolver.GenerateAndWriteUserSecretsId(csprojPath);

        var extractedId = CsprojResolver.ExtractUserSecretsId(csprojPath);
        Assert.Equal(newId, extractedId);
        Assert.NotEqual("old-guid-here", newId);
    }

    [Fact]
    public void ResolveProjectId_ExplicitName_ReturnsName()
    {
        var id = CsprojResolver.ResolveProjectId("my-explicit-name");
        Assert.Equal("my-explicit-name", id);
    }

    [Fact]
    public void ResolveProjectId_ExplicitProjectPath_ExtractsId()
    {
        var csprojPath = CreateCsproj("path-based-guid");

        var id = CsprojResolver.ResolveProjectId(projectPath: csprojPath);

        Assert.Equal("path-based-guid", id);
    }

    [Fact]
    public void ResolveProjectId_AutoDetect_FindsCsprojInDirectory()
    {
        CreateCsproj("auto-detected-guid");
        var originalDir = Environment.CurrentDirectory;
        Environment.CurrentDirectory = _tempDir;

        try
        {
            var id = CsprojResolver.ResolveProjectId();
            Assert.Equal("auto-detected-guid", id);
        }
        finally
        {
            Environment.CurrentDirectory = originalDir;
        }
    }

    private string CreateCsproj(string userSecretsId, string? fileName = null)
    {
        var csprojPath = Path.Combine(_tempDir, fileName ?? $"{Guid.NewGuid():N}.csproj");
        var xml = $@"<Project Sdk=""Microsoft.NET.Sdk"">
  <PropertyGroup>
    <TargetFramework>net8.0</TargetFramework>
    <UserSecretsId>{userSecretsId}</UserSecretsId>
  </PropertyGroup>
</Project>";
        File.WriteAllText(csprojPath, xml);
        return csprojPath;
    }
}
