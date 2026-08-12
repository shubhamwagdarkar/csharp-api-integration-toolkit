using ApiToolkit.Clients;
using ApiToolkit.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ApiToolkit.Extensions;

/// <summary>
/// <see cref="IServiceCollection"/> extension methods for registering the enterprise API toolkit.
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="IServiceNowClient"/>, <see cref="IJiraClient"/>, and
    /// <see cref="IPagerDutyClient"/> with Polly retry and memory caching.
    /// </summary>
    /// <example>
    /// <code>
    /// services.AddEnterpriseClients(options =>
    /// {
    ///     options.ServiceNow.InstanceUrl = "https://your-instance.service-now.com";
    ///     options.ServiceNow.Username    = "admin";
    ///     options.ServiceNow.Password    = Environment.GetEnvironmentVariable("SNOW_PASS")!;
    ///     options.Jira.Url               = "https://your-org.atlassian.net";
    ///     options.Jira.Email             = "you@company.com";
    ///     options.Jira.Token             = Environment.GetEnvironmentVariable("JIRA_TOKEN")!;
    ///     options.PagerDuty.ApiKey       = Environment.GetEnvironmentVariable("PD_API_KEY")!;
    ///     options.Resilience.MaxRetries  = 3;
    ///     options.Cache.TtlSeconds       = 300;
    /// });
    /// </code>
    /// </example>
    public static IServiceCollection AddEnterpriseClients(
        this IServiceCollection services,
        Action<ApiToolkitOptions> configure)
    {
        var options = new ApiToolkitOptions();
        configure(options);

        services.AddSingleton(options);
        services.AddMemoryCache();

        services.AddHttpClient<IServiceNowClient, ServiceNowClient>();
        services.AddHttpClient<IJiraClient, JiraClient>();
        services.AddHttpClient<IPagerDutyClient, PagerDutyClient>();

        return services;
    }
}
