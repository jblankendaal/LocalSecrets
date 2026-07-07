using Microsoft.Extensions.Configuration;

namespace LocalSecrets.Configuration;

/// <summary>
/// Configuration source for LocalSecrets. Adds encrypted secrets to the .NET configuration pipeline
/// after verifying human presence via OS-native permission dialog.
/// </summary>
public sealed class LocalSecretsConfigurationSource : IConfigurationSource
{
    private readonly LocalSecretsOptions _options;

    /// <summary>
    /// Creates a new configuration source.
    /// </summary>
    public LocalSecretsConfigurationSource(LocalSecretsOptions options)
    {
        _options = options;
    }

    /// <inheritdoc />
    public IConfigurationProvider Build(IConfigurationBuilder builder)
    {
        return new LocalSecretsConfigurationProvider(_options);
    }
}

/// <summary>
/// Options for LocalSecrets configuration.
/// </summary>
public sealed class LocalSecretsOptions
{
    /// <summary>
    /// The project identifier — either a UserSecretsId GUID, an explicit project name,
    /// or null to auto-detect from the current directory's .csproj.
    /// </summary>
    public string? ProjectName { get; set; }

    /// <summary>
    /// Path to a .csproj file to extract the UserSecretsId from.
    /// </summary>
    public string? ProjectPath { get; set; }

    /// <summary>
    /// Maximum time to wait for the user to respond to the permission dialog.
    /// Default: 30 seconds.
    /// </summary>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// If true, the app will start without secrets if the user denies or the dialog times out.
    /// If false, an exception is thrown on denial. Default: true.
    /// </summary>
    public bool Optional { get; set; } = true;
}
