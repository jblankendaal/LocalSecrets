LocalSecrets
============

Encrypted, permission-gated secrets storage for .NET -- prevents AI coding
agents from reading your secrets.

TABLE OF CONTENTS
─────────────────
  1.  What is LocalSecrets?
  2.  The Problem It Solves
  3.  How It Works
  4.  Installation
  5.  CLI Reference
  6.  .NET Integration
  7.  Storage & File Format
  8.  Security Model
  9.  Migrating from dotnet user-secrets
  10. Troubleshooting
  11. Requirements
  12. License


1. WHAT IS LOCALSECRETS?
────────────────────────

LocalSecrets is a .NET library and CLI tool that stores your application
secrets outside your project directory, encrypted with AES-256-GCM, and
requires an OS-native GUI dialog to grant access at runtime.

It was built to solve one specific problem: AI coding agents (Claude Code,
GitHub Copilot, Cursor, etc.) can read any file you can. They search your
project for appsettings.json, user-secrets, .env files, and environment
variables. LocalSecrets puts a human-in-the-loop GUI gate in front of your
secrets that no AI agent can click through.

Key features:
  - AES-256-GCM encryption at rest
  - macOS Keychain integration for the master encryption key
  - osascript GUI permission dialog on every access
  - Full .NET IConfiguration pipeline integration
  - Compatible with dotnet user-secrets workflow (UserSecretsId, JSON format)
  - CLI with stdin/file import, hidden-value prompts, and csproj auto-detection


2. THE PROBLEM IT SOLVES
─────────────────────────

AI coding agents have full filesystem access. They can:

  cat appsettings.json           # finds your API keys
  cat .env                       # finds your connection strings
  dotnet user-secrets list       # finds all your secrets
  env                            # finds injected environment variables
  printenv | grep -i secret      # finds your runtime secrets

LocalSecrets stops all of these by:

  a) Storing secrets OUTSIDE your project directory
     -> AI agents scoped to your repo can't find them

  b) Encrypting secrets at rest with AES-256-GCM
     -> Even if found, the file is unreadable without the master key

  c) Showing an OS-native GUI dialog before decrypting
     -> AI agents cannot click buttons in GUI dialogs
     -> Only a human at the keyboard can grant access

  d) Storing the master key in macOS Keychain
     -> The key is never in plaintext on disk
     -> Keychain access can require additional authentication


3. HOW IT WORKS
────────────────

  App starts
    |
    v
  builder.Configuration.AddLocalSecrets()
    |
    v
  [Check] Does ~/.local-secrets/{project}/secrets.enc exist?
    |
    +-- No  --> skip (or throw if Optional=false)
    |
    v Yes
  [GUI Dialog] osascript display dialog:
    +--------------------------------------------------+
    |  Local Secrets                                    |
    |  'MyApp' wants to read secrets for 'my-project'.  |
    |                                                   |
    |              [Deny]        [Allow]                |
    +--------------------------------------------------+
    |
    +-- Deny / timeout --> skip (or throw)
    |
    v Allow
  [Keychain] Read master key from macOS Keychain
    |
    v
  [Decrypt] AES-256-GCM decrypt secrets.enc
    |
    v
  [Configure] Populate IConfiguration with keys:
    config["ApiKey"]       = "sk-abc123"
    config["ConnectionStrings:MongoUrl"] = "mongodb://..."
    |
    v
  App uses secrets normally via IConfiguration / IOptions<T>


4. INSTALLATION
────────────────

4.1 Install the CLI tool

  cd LocalSecrets/
  dotnet pack src/LocalSecrets.Cli/ -c Release -o ./nupkg
  dotnet tool install -g --add-source ./nupkg LocalSecrets.Cli

  Verify:
  dotnet local-secrets --help

  (Once published to NuGet: dotnet tool install -g LocalSecrets.Cli)

4.2 Add the NuGet package to your project

  cd MyApp/
  dotnet add package LocalSecrets

  (Currently from local source; eventually from NuGet.org)

4.3 Initialize LocalSecrets (one-time setup)

  dotnet local-secrets init

  This creates:
    ~/.local-secrets/            (chmod 700)
    ~/.local-secrets/.master-key (stored in macOS Keychain, or chmod 600 file)

4.4 (Optional) Initialize UserSecretsId in your .csproj

  If your project doesn't yet have a <UserSecretsId>, run:

  dotnet user-secrets init       (creates the GUID in your .csproj)

  Or just use local-secrets with an explicit project name, and it will
  auto-generate one if a .csproj is found.


5. CLI REFERENCE
─────────────────

5.1 init -- Initialize LocalSecrets

  dotnet local-secrets init

  One-time setup. Generates a 256-bit AES master key and stores it in the
  macOS Keychain. Creates ~/.local-secrets/ with restrictive permissions.
  Safe to run multiple times -- it will report "already initialized" if the
  master key already exists.

5.2 set -- Store secrets

  Single key:
    dotnet local-secrets set --key ApiKey --value "sk-abc123"
    dotnet local-secrets set my-app --key ApiKey --value "sk-abc123"

  Hidden value prompt (no shell history, no screen echo):
    dotnet local-secrets set --key ApiKey
    Enter value for 'ApiKey': ****

  Import from JSON file:
    dotnet local-secrets set --file secrets.json
    dotnet local-secrets set my-app --file secrets.json

  Pipe from stdin (matches dotnet user-secrets behavior):
    cat secrets.json | dotnet local-secrets set
    echo '{"ApiKey":"sk-abc"}' | dotnet local-secrets set my-app

  With .csproj UserSecretsId:
    dotnet local-secrets set --project ./MyApp.csproj --key ApiKey --value "val"

  The JSON format is a flat dictionary of string->string:
    {
      "ApiKey": "sk-abc123",
      "ConnectionString": "Server=localhost;Database=mydb;",
      "StorageKey": "DefaultEndpointsProtocol=https;..."
    }

  All keys are merged with existing secrets -- existing keys not in the
  input are preserved.

5.3 list -- List projects or keys

  List all projects:
    dotnet local-secrets list

    Output:
    LocalSecrets projects:
      a1b2c3d4-e5f6-7890-abcd-ef1234567890 (3 key(s), modified: 2026-07-07 14:30)
      my-app                               (2 key(s), modified: 2026-07-07 12:00)

  List keys in a project (values are never shown):
    dotnet local-secrets list my-app
    dotnet local-secrets list --project ./MyApp.csproj

    Output:
    Keys for project 'my-app' (modified: 2026-07-07 14:30):
      ApiKey
      ConnectionString
      StorageKey

5.4 get -- Read a secret value

  dotnet local-secrets get my-app --key ApiKey
  dotnet local-secrets get --project ./MyApp.csproj --key ConnectionString

  CAUTION: This command triggers the macOS permission dialog. An AI agent
  cannot click "Allow", so the secret is protected. However, once you click
  Allow, the value is printed to stdout -- be mindful of your terminal
  scrollback and screen sharing.

5.5 remove -- Delete secrets

  Remove a single key:
    dotnet local-secrets remove my-app --key ApiKey

  Remove all secrets for a project:
    dotnet local-secrets remove my-app
    Remove ALL secrets for project 'my-app'? [y/N]: y
    Removed all secrets for project 'my-app'.

5.6 import -- Import from dotnet user-secrets

  dotnet local-secrets import --from dotnet-user-secrets my-app
  dotnet local-secrets import --project ./MyApp.csproj --from dotnet-user-secrets

  Reads from ~/.microsoft/usersecrets/<UserSecretsId>/secrets.json and
  copies all key-value pairs into LocalSecrets (encrypted). The original
  dotnet user-secrets file is NOT modified or deleted. You should manually
  clear it afterward:

  dotnet user-secrets clear

5.7 deny -- Clear permission cache

  dotnet local-secrets deny

  Clears the in-memory permission cache. The next access will show the
  permission dialog again, even if you previously clicked "Allow" in this
  session.

5.8 Common options

  --project <path>
      Uses the <UserSecretsId> GUID from the specified .csproj file as the
      project identifier. Without this, the CLI auto-detects a .csproj in
      the current directory. If none found, a project name must be provided
      as a positional argument.

  Positional project name
      The last positional argument is used as the project identifier.
      Examples:
        dotnet local-secrets set my-app --key K --value V
        dotnet local-secrets list my-app
        dotnet local-secrets get my-app --key K


6. .NET INTEGRATION
────────────────────

6.1 Basic usage

  // Program.cs
  var builder = WebApplication.CreateBuilder(args);

  // Auto-detect project from .csproj UserSecretsId in current directory
  builder.Configuration.AddLocalSecrets();

  // Access secrets — same key names you used in the CLI
  var apiKey = builder.Configuration["ApiKey"];

  var app = builder.Build();
  app.Run();

6.2 Explicit project name

  builder.Configuration.AddLocalSecrets("my-app");

6.3 From a specific .csproj

  builder.Configuration.AddLocalSecretsFromProject("../MyApp.csproj");

6.4 Full options

  builder.Configuration.AddLocalSecrets(options =>
  {
      // Project identifier (null = auto-detect from .csproj UserSecretsId)
      options.ProjectName = "my-app";

      // Path to a .csproj file (reads its <UserSecretsId>)
      options.ProjectPath = "./MyApp.csproj";

      // Max wait for user to respond to permission dialog (default: 30s)
      options.Timeout = TimeSpan.FromSeconds(60);

      // If true: app starts without secrets if denied or not found (default: true)
      // If false: throws exception on denial -- use for apps that MUST have secrets
      options.Optional = false;
  });

6.5 Binding to strongly-typed options

  // Define a class matching your secrets keys
  public class MyApiSecrets
  {
      public string ApiKey { get; set; } = "";
      public string ConnectionString { get; set; } = "";
  }

  // Program.cs
  builder.Services.Configure<MyApiSecrets>(
      builder.Configuration.GetSection("LocalSecrets"));

  // In your service/controller (via DI):
  public class MyService
  {
      public MyService(IOptions<MyApiSecrets> secrets)
      {
          var apiKey = secrets.Value.ApiKey;
      }
  }

6.6 Configuration key format

  Secrets are registered with the exact key names you used in the CLI.
  This matches how dotnet user-secrets works — no prefix, no magic:

    CLI:   dotnet local-secrets set --key ApiKey --value "sk-abc"
    App:   config["ApiKey"]  -->  "sk-abc"

    CLI:   dotnet local-secrets set --key ConnectionStrings:Default --value "..."
    App:   config["ConnectionStrings:Default"]  -->  "..."

  For strongly-typed binding with IOptions<T>, bind directly to the
  configuration root or to a section matching your key structure.

6.7 Runtime behavior

  - The permission dialog appears during IConfigurationProvider.Load(),
    which runs once at app startup (during builder.Build() or first access).
  - If the user clicks "Deny" or the dialog times out:
      Optional=true  (default) -> app starts normally, secrets are absent
      Optional=false           -> UnauthorizedAccessException is thrown
  - If the user clicks "Allow", the decision is cached in-memory for the
    lifetime of the process. Restarting the app shows the dialog again.
  - If secrets.enc doesn't exist or can't be decrypted, the behavior follows
    the Optional flag (skip or throw).


7. STORAGE & FILE FORMAT
─────────────────────────

7.1 Directory layout

  ~/.local-secrets/
  ├── .master-key                # 256-bit AES key, base64-encoded
  │                              # Stored in macOS Keychain if available
  │                              # Falls back to this file (chmod 600)
  │
  ├── a1b2c3d4-e5f6-7890-abcd/  # Project directory (UserSecretsId GUID)
  │   ├── config.json             # Unencrypted metadata
  │   └── secrets.enc             # AES-256-GCM encrypted JSON
  │
  └── my-custom-name/            # Project directory (explicit name)
      ├── config.json
      └── secrets.enc

7.2 config.json

  {
    "CreatedAt": "2026-07-07T14:30:00.0000000+02:00",
    "ModifiedAt": "2026-07-07T15:00:00.0000000+02:00",
    "Keys": ["ApiKey", "ConnectionString", "StorageKey"]
  }

  This file is NOT encrypted. It only stores metadata (key names and
  timestamps) so you can list available keys without decrypting the secrets.

7.3 secrets.enc

  Base64-encoded JSON containing the AES-256-GCM encrypted payload:
  {
    "Version": 1,
    "Nonce": "<base64 12 bytes>",
    "Salt": "<base64 16 bytes>",
    "Ciphertext": "<base64 encrypted data>",
    "Tag": "<base64 16 bytes>"
  }

  Encryption details:
    - Algorithm:    AES-256-GCM
    - Key:          256 bits, derived from master key via PBKDF2
    - PBKDF2:       HMAC-SHA256, 600,000 iterations, random 16-byte salt
    - Nonce:        96 bits (12 bytes), randomly generated per encryption
    - Tag:          128 bits (16 bytes), GCM authentication tag
    - Plaintext:    UTF-8 encoded JSON string of the secrets dictionary

  The salt is unique per write. The nonce is unique per encryption. The
  GCM tag ensures integrity -- any modification to the ciphertext will
  cause decryption to fail with a cryptographic exception.


8. SECURITY MODEL
──────────────────

8.1 Threat: AI agent reads secrets from the project directory

  -> MITIGATION: Secrets are stored in ~/.local-secrets/, outside the
     project directory. AI agents scoped to your repo cannot find them.

8.2 Threat: AI agent discovers the secrets file path and reads it

  -> MITIGATION: secrets.enc is AES-256-GCM encrypted. Without the master
     key, the file is unreadable. The ciphertext contains no plaintext
     markers or identifiable structure.

8.3 Threat: AI agent discovers the master key file

  -> MITIGATION: The master key is stored in the macOS Keychain, not as
     a plaintext file. When the file fallback is used, it is chmod 600
     (only the owning user can read it). An AI agent could read it if it
     knows the path, but the permission dialog is still required before
     the library will use it.

8.4 Threat: AI agent tampers with the secrets file

  -> MITIGATION: AES-256-GCM is an authenticated encryption mode. Any
     modification to the ciphertext or authentication tag will cause
     decryption to fail with a CryptographicException. The library
     treats decryption failure as "no secrets available" (or throws,
     depending on the Optional setting).

8.5 Threat: AI agent runs the CLI to list or get secrets

  -> MITIGATION: The 'list' command only shows key names (metadata),
     never values. The 'get' command triggers the macOS permission dialog,
     which the AI cannot click. The dialog defaults to "Deny" and has a
     timeout.

8.6 Threat: AI agent connects to the library at runtime

  -> MITIGATION: There is no daemon or IPC. The permission dialog is
     shown inline by the in-process library. There is nothing for the
     AI to connect to.

8.7 Threat: AI agent floods the user with permission dialogs

  -> MITIGATION: The permission decision is cached in-memory for the
     lifetime of the process. The dialog appears at most once per
     application startup. There is no daemon that could be spammed
     across restarts.

8.8 Threat: AI agent reads secrets from process memory

  -> MITIGATION: This is outside the threat model. Once secrets are
     loaded into IConfiguration, they are in the .NET process memory.
     A debugger or memory dump could read them. This is the same for
     all configuration sources. LocalSecrets protects the secrets at
     rest and during the access decision -- not after they are loaded.

8.9 What LocalSecrets does NOT protect against

  - Root / administrator access to your machine
  - Memory dumps or debugger attachment to the running process
  - Keyloggers or screen capture malware
  - Social engineering the user into clicking "Allow"
  - Physical access to an unlocked machine
  - The user intentionally sharing secrets after access is granted


9. MIGRATING FROM DOTNET USER-SECRETS
──────────────────────────────────────

9.1 Quick migration

  # 1. Initialize LocalSecrets
  dotnet local-secrets init

  # 2. Import your existing secrets
  dotnet local-secrets import --project ./MyApp.csproj --from dotnet-user-secrets

  # 3. Verify the import
  dotnet local-secrets list

  # 4. Update your Program.cs
  #    Change:  builder.Configuration.AddUserSecrets<Program>()
  #    To:      builder.Configuration.AddLocalSecrets()
  #
  #    Or if you have an explicit UserSecretsId in your csproj, it just works:
  #    builder.Configuration.AddLocalSecrets()

  # 5. Clear the old dotnet user-secrets (optional)
  dotnet user-secrets clear

  # 6. Test your app -- the permission dialog should appear on first access

9.2 If your .csproj doesn't have a UserSecretsId

  The import command will offer to generate one. Or you can create one
  manually:

  dotnet user-secrets init

  Then run the import command above.

9.3 Accessing secrets -- before and after

  Before (dotnet user-secrets):
    builder.Configuration.AddUserSecrets<Program>();
    var key = config["ApiKey"];

  After (LocalSecrets):
    builder.Configuration.AddLocalSecrets();
    var key = config["ApiKey"];


10. TROUBLESHOOTING
────────────────────

10.1 "LocalSecrets has not been initialized"

  Run: dotnet local-secrets init
  This creates the master key and ~/.local-secrets/ directory.

10.2 "No LocalSecrets found for project"

  You haven't added any secrets yet. Run:
    dotnet local-secrets set --key MyKey --value "my-value"
  Or import from an existing source.

10.3 "Permission denied" when running the CLI 'get' command

  You clicked "Deny" on the macOS dialog (or it timed out). Run:
    dotnet local-secrets deny
  To clear the cache, then try again.

10.4 Permission dialog doesn't appear (app starts silently without secrets)

  Check that:
    - Optional is true (default) -- the app won't throw on denial
    - ~/.local-secrets/{project}/secrets.enc exists
    - osascript is available at /usr/bin/osascript
    - Your terminal has permission to show GUI dialogs (System Preferences
      > Privacy & Security > Automation)

  If osascript is not available (e.g., SSH session, CI), the library
  returns empty configuration. Secrets are never revealed without the
  GUI dialog.

10.5 "Failed to decrypt" / CryptographicException

  The secrets file may be corrupted or the master key may have changed.
  If you ran 'init' again, a new master key was generated and old secrets
  are no longer decryptable. You'll need to re-add your secrets.

10.6 Build error NU5039: README.md does not exist

  This was fixed in the current version. The .csproj files now include the
  README.md from the solution root via:
    <None Include="../../README.md" Pack="true" PackagePath="\" />

10.7 "No .csproj found" when running CLI commands

  You're not in a .NET project directory. Either:
    - cd to your project directory first
    - Use --project <path> to point to a .csproj
    - Use an explicit project name as a positional argument


11. REQUIREMENTS
─────────────────

  - .NET 10.0 or later
  - macOS (uses osascript and macOS Keychain)
  - Terminal with GUI access (for permission dialogs)
    (SSH-only sessions cannot show dialogs; the library skips gracefully)


12. LICENSE
────────────

MIT License

Copyright (c) 2026 Jeroen Blankendaal

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
