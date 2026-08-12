using Xunit;
using ApiToolkit.Clients;
using ApiToolkit.Configuration;
using ApiToolkit.Extensions;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace ApiToolkit.Tests.Extensions;

public sealed class ServiceCollectionExtensionsTests
{
    private static IServiceProvider BuildProvider(Action<ApiToolkitOptions>? configure = null)
    {
        var services = new ServiceCollection();
        services.AddEnterpriseClients(opts =>
        {
            opts.ServiceNow.InstanceUrl = "https://dev.service-now.com";
            opts.ServiceNow.Username    = "admin";
            opts.ServiceNow.Password    = "pass";
            opts.Jira.Url              = "https://myorg.atlassian.net";
            opts.Jira.Email            = "user@example.com";
            opts.Jira.Token            = "tok";
            opts.PagerDuty.ApiKey      = "key";
            configure?.Invoke(opts);
        });
        return services.BuildServiceProvider();
    }

    [Fact]
    public void AddEnterpriseClients_RegistersApiToolkitOptions()
    {
        var provider = BuildProvider();
        var options = provider.GetRequiredService<ApiToolkitOptions>();
        options.Should().NotBeNull();
        options.ServiceNow.InstanceUrl.Should().Be("https://dev.service-now.com");
    }

    [Fact]
    public void AddEnterpriseClients_RegistersIServiceNowClient()
    {
        var provider = BuildProvider();
        var client = provider.GetRequiredService<IServiceNowClient>();
        client.Should().NotBeNull().And.BeAssignableTo<IServiceNowClient>();
    }

    [Fact]
    public void AddEnterpriseClients_RegistersIJiraClient()
    {
        var provider = BuildProvider();
        var client = provider.GetRequiredService<IJiraClient>();
        client.Should().NotBeNull().And.BeAssignableTo<IJiraClient>();
    }

    [Fact]
    public void AddEnterpriseClients_RegistersIPagerDutyClient()
    {
        var provider = BuildProvider();
        var client = provider.GetRequiredService<IPagerDutyClient>();
        client.Should().NotBeNull().And.BeAssignableTo<IPagerDutyClient>();
    }

    [Fact]
    public void AddEnterpriseClients_ReturnsIServiceCollection_ForChaining()
    {
        var services = new ServiceCollection();
        var result = services.AddEnterpriseClients(opts =>
        {
            opts.ServiceNow.InstanceUrl = "https://dev.service-now.com";
            opts.ServiceNow.Username    = "admin";
            opts.ServiceNow.Password    = "pass";
            opts.Jira.Url              = "https://x.atlassian.net";
            opts.Jira.Email            = "a@b.com";
            opts.Jira.Token            = "t";
            opts.PagerDuty.ApiKey      = "k";
        });

        result.Should().BeSameAs(services);
    }

    [Fact]
    public void AddEnterpriseClients_AppliesResilienceOptions()
    {
        var provider = BuildProvider(opts => opts.Resilience.MaxRetries = 5);
        var options = provider.GetRequiredService<ApiToolkitOptions>();
        options.Resilience.MaxRetries.Should().Be(5);
    }

    [Fact]
    public void AddEnterpriseClients_AppliesCacheOptions()
    {
        var provider = BuildProvider(opts => opts.Cache.TtlSeconds = 120);
        var options = provider.GetRequiredService<ApiToolkitOptions>();
        options.Cache.TtlSeconds.Should().Be(120);
    }

    [Fact]
    public void AddEnterpriseClients_OptionsDefaults_AreCorrect()
    {
        var provider = BuildProvider();
        var options = provider.GetRequiredService<ApiToolkitOptions>();
        options.Resilience.MaxRetries.Should().Be(3);
        options.Cache.TtlSeconds.Should().Be(300);
    }
}
