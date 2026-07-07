using System.Text.Json;
using LocalSecrets;
using LocalSecrets.Encryption;
using LocalSecrets.Keychain;
using LocalSecrets.Permission;
using LocalSecrets.Project;

namespace LocalSecrets.Cli;

/// <summary>
/// CLI tool for managing LocalSecrets — encrypted, permission-gated secrets storage.
/// Mirrors dotnet user-secrets workflow but adds AES-256-GCM encryption and OS-native permission dialogs.
/// </summary>
public static class Program
{
    /// <summary>Main entry point.</summary>
    public static int Main(string[] args)
    {
        if (args.Length == 0)
        {
            PrintUsage();
            return 1;
        }

        try
        {
            var command = args[0].ToLowerInvariant();
            var remainingArgs = args[1..];

            return command switch
            {
                "init" => InitCommand(),
                "set" => SetCommand(remainingArgs),
                "list" => ListCommand(remainingArgs),
                "get" => GetCommand(remainingArgs),
                "remove" => RemoveCommand(remainingArgs),
                "import" => ImportCommand(remainingArgs),
                "allow" => AllowCommand(remainingArgs),
                "deny" => DenyCommand(remainingArgs),
                "-h" or "--help" or "help" => PrintUsageAndExit(),
                _ => UnknownCommand(command)
            };
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Error: {ex.Message}");
            return 1;
        }
    }

    // ─── init ────────────────────────────────────────────────────────────

    private static int InitCommand()
    {
        var secretsDir = SecretFileStore.DefaultSecretsDirectory;
        Directory.CreateDirectory(secretsDir);
        TryChmod(secretsDir, "700");

        var keychain = new MacOsKeychainService(secretsDir);

        if (keychain.MasterKeyExists())
        {
            Console.WriteLine("LocalSecrets is already initialized.");
            Console.WriteLine($"  Secrets directory: {secretsDir}");
            return 0;
        }

        var masterKey = EncryptionService.GenerateKey();
        keychain.SaveMasterKey(masterKey);

        Console.WriteLine("LocalSecrets initialized successfully.");
        Console.WriteLine($"  Secrets directory: {secretsDir}");
        Console.WriteLine("  Master key stored in macOS Keychain.");
        return 0;
    }

    // ─── set ─────────────────────────────────────────────────────────────

    private static int SetCommand(string[] args)
    {
        var (flags, positional) = ParseFlags(args, "--project", "--key", "--value", "--file");
        var projectPath = flags.GetValueOrDefault("--project");
        var key = flags.GetValueOrDefault("--key");
        var value = flags.GetValueOrDefault("--value");
        var file = flags.GetValueOrDefault("--file");
        var projectName = positional.Length > 0 ? positional[0] : null;

        var projectId = ResolveProjectId(projectName, projectPath);

        // Mode 1: --file (bulk import from JSON file)
        if (file is not null)
            return SetFromFile(projectId, file);

        // Mode 2: stdin pipe (reads JSON from stdin, like dotnet user-secrets)
        if (key is null && value is null && file is null && !Console.IsInputRedirected)
        {
            Console.Error.WriteLine("Usage: dotnet local-secrets set [--project <path>] [--key <key> --value <value>] [--file <path>] [project-name]");
            Console.Error.WriteLine("   or: cat secrets.json | dotnet local-secrets set [--project <path>] [project-name]");
            return 1;
        }

        if (key is null && value is null)
            return SetFromStdin(projectId);

        // Mode 3: single key (--key, optionally --value)
        if (key is null)
        {
            Console.Error.WriteLine("The --key option is required when not piping from stdin.");
            return 1;
        }

        if (value is null)
        {
            Console.Write($"Enter value for '{key}': ");
            value = ReadSecretValue();
            if (string.IsNullOrEmpty(value))
            {
                Console.Error.WriteLine("Value cannot be empty.");
                return 1;
            }
        }

        return SetSingleKey(projectId, key, value);
    }

    private static int SetFromFile(string projectId, string filePath)
    {
        if (!File.Exists(filePath))
        {
            Console.Error.WriteLine($"File not found: {filePath}");
            return 1;
        }

        var json = File.ReadAllText(filePath);
        return ImportJson(projectId, json);
    }

    private static int SetFromStdin(string projectId)
    {
        var json = Console.In.ReadToEnd();
        if (string.IsNullOrWhiteSpace(json))
        {
            Console.Error.WriteLine("No input received on stdin.");
            return 1;
        }
        return ImportJson(projectId, json);
    }

    private static int ImportJson(string projectId, string json)
    {
        Dictionary<string, string> incoming;
        try
        {
            incoming = FlattenJson(json);
        }
        catch (JsonException ex)
        {
            Console.Error.WriteLine($"Invalid JSON: {ex.Message}");
            return 1;
        }

        if (incoming.Count == 0)
        {
            Console.Error.WriteLine("No key-value pairs found in the JSON input.");
            return 1;
        }

        var secretsDir = SecretFileStore.DefaultSecretsDirectory;
        var fileStore = new SecretFileStore(secretsDir);
        var keychain = new MacOsKeychainService(secretsDir);
        var masterKey = RequireMasterKey(keychain);

        var existing = fileStore.LoadSecrets(projectId, masterKey) ?? new Dictionary<string, string>();
        foreach (var (k, v) in incoming)
        {
            existing[k] = v;
        }

        fileStore.SaveSecrets(projectId, existing, masterKey);
        Console.WriteLine($"Successfully saved {incoming.Count} secret(s) to project '{projectId}'.");
        return 0;
    }

    private static int SetSingleKey(string projectId, string key, string value)
    {
        var secretsDir = SecretFileStore.DefaultSecretsDirectory;
        var fileStore = new SecretFileStore(secretsDir);
        var keychain = new MacOsKeychainService(secretsDir);
        var masterKey = RequireMasterKey(keychain);

        var existing = fileStore.LoadSecrets(projectId, masterKey) ?? new Dictionary<string, string>();
        existing[key] = value;
        fileStore.SaveSecrets(projectId, existing, masterKey);

        Console.WriteLine($"Successfully saved '{key}' to project '{projectId}'.");
        return 0;
    }

    // ─── list ────────────────────────────────────────────────────────────

    private static int ListCommand(string[] args)
    {
        var (flags, positional) = ParseFlags(args, "--project");
        var projectPath = flags.GetValueOrDefault("--project");

        var secretsDir = SecretFileStore.DefaultSecretsDirectory;
        var fileStore = new SecretFileStore(secretsDir);

        if (positional.Length == 0 && projectPath is null)
        {
            var projects = fileStore.ListProjects().ToList();
            if (projects.Count == 0)
            {
                Console.WriteLine("No LocalSecrets projects found.");
                return 0;
            }

            Console.WriteLine("LocalSecrets projects:");
            foreach (var proj in projects)
            {
                var config = fileStore.GetConfig(proj);
                var keyCount = config?.Keys.Count ?? 0;
                var modified = config?.ModifiedAt.ToString("yyyy-MM-dd HH:mm") ?? "unknown";
                Console.WriteLine($"  {proj} ({keyCount} key(s), modified: {modified})");
            }
            return 0;
        }

        var projectId = ResolveProjectId(
            positional.Length > 0 ? positional[0] : null,
            projectPath);

        var cfg = fileStore.GetConfig(projectId);
        if (cfg is null)
        {
            Console.WriteLine($"No secrets found for project '{projectId}'.");
            return 0;
        }

        Console.WriteLine($"Keys for project '{projectId}' (modified: {cfg.ModifiedAt:yyyy-MM-dd HH:mm}):");
        foreach (var k in cfg.Keys)
        {
            Console.WriteLine($"  {k}");
        }
        return 0;
    }

    // ─── get ─────────────────────────────────────────────────────────────

    private static int GetCommand(string[] args)
    {
        var (flags, positional) = ParseFlags(args, "--project", "--key");
        var projectPath = flags.GetValueOrDefault("--project");
        var key = flags.GetValueOrDefault("--key");

        if (key is null)
        {
            Console.Error.WriteLine("The --key option is required.");
            return 1;
        }

        var projectId = ResolveProjectId(
            positional.Length > 0 ? positional[0] : null,
            projectPath);

        var secretsDir = SecretFileStore.DefaultSecretsDirectory;
        var fileStore = new SecretFileStore(secretsDir);
        var keychain = new MacOsKeychainService(secretsDir);
        var masterKey = RequireMasterKey(keychain);

        // Show permission dialog (security boundary!)
        var appName = "local-secrets CLI";
        var dialog = new MacOsPermissionDialog();
        if (!dialog.RequestPermission(projectId, appName, TimeSpan.FromSeconds(60)))
        {
            Console.Error.WriteLine("Permission denied.");
            return 1;
        }

        var secrets = fileStore.LoadSecrets(projectId, masterKey);
        if (secrets is null || !secrets.TryGetValue(key, out var value))
        {
            Console.Error.WriteLine($"Key '{key}' not found in project '{projectId}'.");
            return 1;
        }

        Console.WriteLine(value);
        return 0;
    }

    // ─── remove ──────────────────────────────────────────────────────────

    private static int RemoveCommand(string[] args)
    {
        var (flags, positional) = ParseFlags(args, "--project", "--key");
        var projectPath = flags.GetValueOrDefault("--project");
        var key = flags.GetValueOrDefault("--key");

        var projectId = ResolveProjectId(
            positional.Length > 0 ? positional[0] : null,
            projectPath);

        var secretsDir = SecretFileStore.DefaultSecretsDirectory;
        var fileStore = new SecretFileStore(secretsDir);

        if (!fileStore.ProjectExists(projectId))
        {
            Console.WriteLine($"No secrets found for project '{projectId}'.");
            return 0;
        }

        // Remove entire project if no specific key
        if (key is null)
        {
            Console.Write($"Remove ALL secrets for project '{projectId}'? [y/N]: ");
            var response = Console.ReadLine()?.Trim().ToLowerInvariant();
            if (response != "y" && response != "yes")
            {
                Console.WriteLine("Cancelled.");
                return 0;
            }

            fileStore.DeleteProject(projectId);
            Console.WriteLine($"Removed all secrets for project '{projectId}'.");
            return 0;
        }

        // Remove specific key
        var keychain = new MacOsKeychainService(secretsDir);
        var masterKey = RequireMasterKey(keychain);
        var secrets = fileStore.LoadSecrets(projectId, masterKey);

        if (secrets is null || !secrets.Remove(key))
        {
            Console.Error.WriteLine($"Key '{key}' not found in project '{projectId}'.");
            return 1;
        }

        fileStore.SaveSecrets(projectId, secrets, masterKey);
        Console.WriteLine($"Removed key '{key}' from project '{projectId}'.");
        return 0;
    }

    // ─── import ──────────────────────────────────────────────────────────

    private static int ImportCommand(string[] args)
    {
        var (flags, positional) = ParseFlags(args, "--project", "--from");
        var projectPath = flags.GetValueOrDefault("--project");
        var from = flags.GetValueOrDefault("--from");

        if (from != "dotnet-user-secrets")
        {
            Console.Error.WriteLine("Usage: dotnet local-secrets import --from dotnet-user-secrets [--project <path>] [project-name]");
            return 1;
        }

        var projectId = ResolveProjectId(
            positional.Length > 0 ? positional[0] : null,
            projectPath);

        var csprojPath = projectPath ?? CsprojResolver.FindCsproj();
        var userSecretsId = csprojPath is not null
            ? CsprojResolver.ExtractUserSecretsId(csprojPath)
            : null;

        if (userSecretsId is null)
        {
            Console.Error.WriteLine(
                "Could not find a <UserSecretsId> in the project file. " +
                "Run 'dotnet user-secrets init' first, or provide an explicit project name.");
            return 1;
        }

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var userSecretsPath = Path.Combine(home, ".microsoft", "usersecrets", userSecretsId, "secrets.json");

        if (!File.Exists(userSecretsPath))
        {
            Console.Error.WriteLine($"dotnet user-secrets file not found at: {userSecretsPath}");
            Console.Error.WriteLine("Run 'dotnet user-secrets set' to add secrets first.");
            return 1;
        }

        var json = File.ReadAllText(userSecretsPath);
        Console.WriteLine($"Importing from dotnet user-secrets ({userSecretsPath})...");
        return ImportJson(projectId, json);
    }

    // ─── allow / deny ────────────────────────────────────────────────────

    private static int AllowCommand(string[] args)
    {
        if (args.Length == 0)
        {
            Console.Error.WriteLine("Usage: dotnet local-secrets allow <project-name>");
            return 1;
        }

        Console.WriteLine("Permission pre-approval is not yet implemented. Use the GUI dialog at runtime.");
        return 0;
    }

    private static int DenyCommand(string[] args)
    {
        MacOsPermissionDialog.ClearCache();
        Console.WriteLine("Permission cache cleared.");
        return 0;
    }

    // ─── Helpers ─────────────────────────────────────────────────────────

    private static string ResolveProjectId(string? projectName, string? projectPath)
    {
        try
        {
            return CsprojResolver.ResolveProjectId(projectName, projectPath);
        }
        catch (InvalidOperationException ex)
        {
            // If no UserSecretsId, try to generate one
            if (projectPath is not null)
            {
                var id = CsprojResolver.ExtractUserSecretsId(projectPath);
                if (id is not null) return id;
                return CsprojResolver.GenerateAndWriteUserSecretsId(projectPath);
            }

            if (projectName is not null)
                return projectName;

            var csproj = CsprojResolver.FindCsproj();
            if (csproj is not null)
            {
                var id = CsprojResolver.ExtractUserSecretsId(csproj);
                if (id is not null) return id;
                id = CsprojResolver.GenerateAndWriteUserSecretsId(csproj);
                Console.WriteLine($"Generated <UserSecretsId>{id}</UserSecretsId> in {csproj}");
                return id;
            }

            throw new InvalidOperationException(
                "Could not determine project identifier. " +
                "Provide an explicit project name, --project path, or run from a .NET project directory.",
                ex);
        }
    }

    private static byte[] RequireMasterKey(MacOsKeychainService keychain)
    {
        var key = keychain.LoadMasterKey();
        if (key is null)
            throw new InvalidOperationException(
                "LocalSecrets has not been initialized. Run 'dotnet local-secrets init' first.");

        return key;
    }

    /// <summary>
    /// Parse JSON into a flat Dictionary&lt;string, string&gt;, collapsing nested objects into
    /// colon-separated keys like .NET configuration does. Arrays are serialized back to JSON.
    /// This allows importing from appsettings.json and other nested config files.
    /// </summary>
    private static Dictionary<string, string> FlattenJson(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var result = new Dictionary<string, string>();
        FlattenElement(doc.RootElement, "", result);
        return result;
    }

    private static void FlattenElement(JsonElement element, string prefix, Dictionary<string, string> result)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var property in element.EnumerateObject())
                {
                    var key = string.IsNullOrEmpty(prefix) ? property.Name : $"{prefix}:{property.Name}";
                    FlattenElement(property.Value, key, result);
                }
                break;

            case JsonValueKind.Array:
                result[prefix] = JsonSerializer.Serialize(element);
                break;

            case JsonValueKind.String:
                result[prefix] = element.GetString()!;
                break;

            case JsonValueKind.Number:
                result[prefix] = element.GetRawText();
                break;

            case JsonValueKind.True:
                result[prefix] = "true";
                break;

            case JsonValueKind.False:
                result[prefix] = "false";
                break;

            case JsonValueKind.Null:
                result[prefix] = "";
                break;
        }
    }

    /// <summary>
    /// Parse command-line flags. Returns a dictionary of flag→value mappings and remaining positional args.
    /// Flags consume the next argument as their value.
    /// </summary>
    private static (Dictionary<string, string?> Flags, string[] Positional) ParseFlags(
        string[] args, params string[] flagNames)
    {
        var flagSet = new HashSet<string>(flagNames);
        var flags = new Dictionary<string, string?>();
        var positional = new List<string>();

        for (var i = 0; i < args.Length; i++)
        {
            if (flagSet.Contains(args[i]) && i + 1 < args.Length)
            {
                flags[args[i]] = args[i + 1];
                i++; // skip the value
            }
            else
            {
                positional.Add(args[i]);
            }
        }

        return (flags, positional.ToArray());
    }

    /// <summary>
    /// Read a secret value from the console without echoing characters.
    /// </summary>
    private static string ReadSecretValue()
    {
        var value = string.Empty;
        ConsoleKeyInfo key;
        do
        {
            key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter)
            {
                Console.WriteLine();
                break;
            }
            if (key.Key == ConsoleKey.Backspace && value.Length > 0)
            {
                value = value[..^1];
                Console.Write("\b \b");
            }
            else if (!char.IsControl(key.KeyChar))
            {
                value += key.KeyChar;
                Console.Write("*");
            }
        } while (true);

        return value;
    }

    private static void TryChmod(string path, string mode)
    {
        try
        {
            using var process = new System.Diagnostics.Process
            {
                StartInfo = new System.Diagnostics.ProcessStartInfo
                {
                    FileName = "/bin/chmod",
                    Arguments = $"{mode} {path}",
                    UseShellExecute = false,
                    CreateNoWindow = true
                }
            };
            process.Start();
            process.WaitForExit(2000);
        }
        catch
        {
            // Best effort
        }
    }

    private static int UnknownCommand(string command)
    {
        Console.Error.WriteLine($"Unknown command: {command}");
        PrintUsage();
        return 1;
    }

    private static int PrintUsageAndExit()
    {
        PrintUsage();
        return 0;
    }

    private static void PrintUsage()
    {
        Console.WriteLine("LocalSecrets — encrypted, permission-gated secrets storage");
        Console.WriteLine();
        Console.WriteLine("Usage: dotnet local-secrets <command> [options] [project-name]");
        Console.WriteLine();
        Console.WriteLine("Commands:");
        Console.WriteLine("  init                          Initialize LocalSecrets (generate master key)");
        Console.WriteLine("  set   [--key <k> --value <v>]  Set a secret value");
        Console.WriteLine("        [--file <path>]           Import secrets from a JSON file");
        Console.WriteLine("        (stdin)                   Import JSON from stdin (pipe support)");
        Console.WriteLine("  list  [project-name]            List all projects or keys in a project");
        Console.WriteLine("  get   --key <key> [project]     Get a secret value (shows permission dialog!)");
        Console.WriteLine("  remove [--key <key>] [project]  Remove a key or entire project");
        Console.WriteLine("  import --from dotnet-user-secrets  Import from dotnet user-secrets");
        Console.WriteLine("  allow <project>                Pre-approve access for a session");
        Console.WriteLine("  deny                           Clear all permission caches");
        Console.WriteLine();
        Console.WriteLine("Options:");
        Console.WriteLine("  --project <path>   Use UserSecretsId from the given .csproj file");
        Console.WriteLine();
        Console.WriteLine("Examples:");
        Console.WriteLine("  dotnet local-secrets init");
        Console.WriteLine("  dotnet local-secrets set --key ApiKey --value \"sk-abc123\"");
        Console.WriteLine("  dotnet local-secrets set --file secrets.json");
        Console.WriteLine("  cat secrets.json | dotnet local-secrets set");
        Console.WriteLine("  dotnet local-secrets set --project ./MyApp.csproj --key ConnStr");
        Console.WriteLine("  dotnet local-secrets list");
        Console.WriteLine("  dotnet local-secrets import --from dotnet-user-secrets");
    }
}
