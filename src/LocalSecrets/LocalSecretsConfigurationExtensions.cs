using LocalSecrets.Configuration;
using Microsoft.Extensions.Configuration;

namespace LocalSecrets;

/// <summary>
/// Extension methods for integrating LocalSecrets with <see cref="IConfigurationBuilder"/>.
/// </summary>
public static class LocalSecretsConfigurationExtensions
{
    /// <summary>
    /// Add LocalSecrets to the configuration pipeline. Auto-detects the project from
    /// the current directory's .csproj file (UserSecretsId). An OS-native permission dialog
    /// is shown on first access — AI coding agents cannot bypass it.
    /// </summary>
    public static IConfigurationBuilder AddLocalSecrets(this IConfigurationBuilder builder)
    {
        return AddLocalSecrets(builder, configure: null);
    }

    /// <summary>
    /// Add LocalSecrets for a specific project name.
    /// </summary>
    /// <param name="builder">The configuration builder.</param>
    /// <param name="projectName">The project identifier (used as the storage key).</param>
    public static IConfigurationBuilder AddLocalSecrets(this IConfigurationBuilder builder, string projectName)
    {
        return AddLocalSecrets(builder, options => options.ProjectName = projectName);
    }

    /// <summary>
    /// Add LocalSecrets with full configuration options.
    /// </summary>
    public static IConfigurationBuilder AddLocalSecrets(
        this IConfigurationBuilder builder,
        Action<LocalSecretsOptions>? configure)
    {
        var options = new LocalSecretsOptions();
        configure?.Invoke(options);

        var source = new LocalSecretsConfigurationSource(options);
        builder.Add(source);
        return builder;
    }

    /// <summary>
    /// Add LocalSecrets by reading the UserSecretsId from a specific .csproj file.
    /// </summary>
    /// <param name="builder">The configuration builder.</param>
    /// <param name="csprojPath">Path to the .csproj file.</param>
    public static IConfigurationBuilder AddLocalSecretsFromProject(
        this IConfigurationBuilder builder,
        string csprojPath)
    {
        return AddLocalSecrets(builder, options => options.ProjectPath = csprojPath);
    }
}
