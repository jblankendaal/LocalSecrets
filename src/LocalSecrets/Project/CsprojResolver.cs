using System.Xml.Linq;

namespace LocalSecrets.Project;

/// <summary>
/// Finds and parses .csproj files to extract the &lt;UserSecretsId&gt; GUID,
/// mirroring how <c>dotnet user-secrets</c> identifies projects.
/// </summary>
public sealed class CsprojResolver
{
    /// <summary>
    /// Try to find a .csproj file in the given directory (or current directory),
    /// and extract its &lt;UserSecretsId&gt;.
    /// Returns null if no .csproj is found or it has no UserSecretsId.
    /// </summary>
    /// <param name="directory">Directory to search, defaults to current.</param>
    /// <returns>The UserSecretsId GUID, or null.</returns>
    public static string? ResolveUserSecretsId(string? directory = null)
    {
        var dir = directory ?? Directory.GetCurrentDirectory();
        var csprojPath = FindCsproj(dir);
        if (csprojPath is null)
            return null;

        return ExtractUserSecretsId(csprojPath);
    }

    /// <summary>
    /// Extract the UserSecretsId from a specific .csproj file path.
    /// Returns null if the file has no UserSecretsId.
    /// </summary>
    public static string? ExtractUserSecretsId(string csprojPath)
    {
        if (!File.Exists(csprojPath))
            return null;

        try
        {
            var doc = XDocument.Load(csprojPath);
            var ns = doc.Root?.GetDefaultNamespace() ?? XNamespace.None;

            var userSecretsIdElement = doc.Root?
                .Elements("PropertyGroup")
                .Elements(ns + "UserSecretsId")
                .FirstOrDefault();

            return userSecretsIdElement?.Value?.Trim();
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Find the first .csproj file in the given directory (non-recursive).
    /// Returns the full path, or null if none found.
    /// </summary>
    public static string? FindCsproj(string? directory = null)
    {
        var dir = directory ?? Directory.GetCurrentDirectory();

        try
        {
            return Directory.EnumerateFiles(dir, "*.csproj", SearchOption.TopDirectoryOnly)
                .FirstOrDefault();
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Resolve the project identifier — first tries .csproj UserSecretsId,
    /// falls back to the explicit project name, or throws if neither is available.
    /// </summary>
    public static string ResolveProjectId(string? projectName = null, string? projectPath = null)
    {
        // 1. Explicit .csproj path
        if (projectPath is not null)
        {
            var id = ExtractUserSecretsId(projectPath);
            if (id is not null)
                return id;

            throw new InvalidOperationException(
                $"The project file '{projectPath}' does not contain a <UserSecretsId>. " +
                "Run 'dotnet user-secrets init' first, or use an explicit project name.");
        }

        // 2. Explicit project name (used directly as the storage key)
        if (projectName is not null)
            return projectName;

        // 3. Auto-detect .csproj in current directory
        var csprojPath = FindCsproj();
        if (csprojPath is not null)
        {
            var id = ExtractUserSecretsId(csprojPath);
            if (id is not null)
                return id;

            throw new InvalidOperationException(
                $"Found '{csprojPath}' but it does not contain a <UserSecretsId>. " +
                "Run 'dotnet user-secrets init' first, or use an explicit project name.");
        }

        throw new InvalidOperationException(
            "No .csproj found in the current directory and no project name provided. " +
            "Either specify a project name, a --project path, or run from a .NET project directory.");
    }

    /// <summary>
    /// Generate a new UserSecretsId GUID and write it into the .csproj file.
    /// Mirrors <c>dotnet user-secrets init</c>.
    /// </summary>
    public static string GenerateAndWriteUserSecretsId(string csprojPath)
    {
        var guid = Guid.NewGuid().ToString();

        var doc = XDocument.Load(csprojPath);
        var ns = doc.Root?.GetDefaultNamespace() ?? XNamespace.None;

        // Find or create the first PropertyGroup
        var propertyGroup = doc.Root?.Elements("PropertyGroup").FirstOrDefault();
        if (propertyGroup is null)
        {
            propertyGroup = new XElement("PropertyGroup");
            doc.Root?.Add(propertyGroup);
        }

        var userSecretsIdElement = propertyGroup.Elements(ns + "UserSecretsId").FirstOrDefault();
        if (userSecretsIdElement is not null)
        {
            userSecretsIdElement.Value = guid;
        }
        else
        {
            propertyGroup.Add(new XElement(ns + "UserSecretsId", guid));
        }

        doc.Save(csprojPath);
        return guid;
    }
}
