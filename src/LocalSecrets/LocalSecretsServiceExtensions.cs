using LocalSecrets.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LocalSecrets;

/// <summary>
/// Extension methods for integrating LocalSecrets with <see cref="IServiceCollection"/>.
/// </summary>
public static class LocalSecretsServiceExtensions
{
    /// <summary>
    /// Register LocalSecrets with the service collection. Auto-detects the project from
    /// the current directory's .csproj file (UserSecretsId).
    /// </summary>
    public static IServiceCollection AddLocalSecrets(this IServiceCollection services)
    {
        return AddLocalSecrets(services, configure: null);
    }

    /// <summary>
    /// Register LocalSecrets for a specific project name with the service collection.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="projectName">The project identifier (used as the storage key).</param>
    public static IServiceCollection AddLocalSecrets(this IServiceCollection services, string projectName)
    {
        return AddLocalSecrets(services, options => options.ProjectName = projectName);
    }

    /// <summary>
    /// Register LocalSecrets with full configuration options.
    /// </summary>
    public static IServiceCollection AddLocalSecrets(
        this IServiceCollection services,
        Action<LocalSecretsOptions>? configure)
    {
        var options = new LocalSecretsOptions();
        configure?.Invoke(options);

        // Add to the configuration builder via the options pattern
        // The actual configuration source is added via IConfigurationBuilder extension.
        // This method exists so users can call builder.Services.AddLocalSecrets()
        // which is a common .NET idiom. We store the options to be picked up later.
        services.AddSingleton(options);

        return services;
    }
}
