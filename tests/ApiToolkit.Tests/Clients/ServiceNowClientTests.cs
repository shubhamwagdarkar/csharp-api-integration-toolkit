using System.Net;
using Xunit;
using ApiToolkit.Clients;
using ApiToolkit.Configuration;
using ApiToolkit.Exceptions;
using ApiToolkit.Models;
using ApiToolkit.Tests.Helpers;
using FluentAssertions;
using Microsoft.Extensions.Caching.Memory;
using Polly;

namespace ApiToolkit.Tests.Clients;

public sealed class ServiceNowClientTests : IDisposable
{
    private readonly MockHttpMessageHandler _handler = new();
    private readonly IMemoryCache _cache;
    private readonly ApiToolkitOptions _options;

    public ServiceNowClientTests()
    {
        _cache = new MemoryCache(new MemoryCacheOptions());
        _options = new ApiToolkitOptions
        {
            ServiceNow = new ServiceNowOptions
            {
                InstanceUrl = "https://dev.service-now.com",
                Username = "admin",
                Password = "pass",
                TimeoutSeconds = 30
            },
            Cache = new CacheOptions { TtlSeconds = 60 },
            Resilience = new ResilienceOptions { MaxRetries = 0 }
        };
    }

    private ServiceNowClient BuildClient()
    {
        var httpClient = new HttpClient(_handler);
        return new ServiceNowClient(httpClient, _options, _cache, ResiliencePipeline<HttpResponseMessage>.Empty);
    }

    // ── CreateIncidentAsync ──────────────────────────────────────────────────

    [Fact]
    public async Task CreateIncidentAsync_ReturnsIncident_OnSuccess()
    {
        _handler.Enqueue(HttpStatusCode.Created, """
            {
              "result": {
                "sys_id": "abc123",
                "number": "INC0001",
                "short_description": "DB down",
                "state": "1",
                "urgency": "2",
                "category": "database",
                "assigned_to": { "display_value": "Alice" },
                "assignment_group": { "display_value": "DBA Team" },
                "sys_created_on": "2024-01-15 10:00:00"
              }
            }
            """);

        var client = BuildClient();
        var result = await client.CreateIncidentAsync(new CreateIncidentRequest(
            "DB down", 1, "database"));

        result.Number.Should().Be("INC0001");
        result.SysId.Should().Be("abc123");
        result.AssignedTo.Should().Be("Alice");
        _handler.RequestCount.Should().Be(1);
    }

    [Fact]
    public async Task CreateIncidentAsync_ThrowsEnterpriseApiException_On4xx()
    {
        _handler.Enqueue(HttpStatusCode.BadRequest, """{"error":{"message":"Invalid urgency"}}""");
        var client = BuildClient();

        var act = () => client.CreateIncidentAsync(new CreateIncidentRequest("x", 3, "test"));
        await act.Should().ThrowAsync<EnterpriseApiException>()
            .Where(e => e.StatusCode == 400 && e.Platform == "ServiceNow");
    }

    [Fact]
    public async Task CreateIncidentAsync_ThrowsEnterpriseApiException_WhenResultNull()
    {
        _handler.Enqueue(HttpStatusCode.OK, """{"result": null}""");
        var client = BuildClient();

        var act = () => client.CreateIncidentAsync(new CreateIncidentRequest("x", 3, "test"));
        await act.Should().ThrowAsync<EnterpriseApiException>();
    }

    // ── GetIncidentAsync ─────────────────────────────────────────────────────

    [Fact]
    public async Task GetIncidentAsync_ReturnsIncident_OnSuccess()
    {
        _handler.Enqueue(HttpStatusCode.OK, """
            {
              "result": [{
                "sys_id": "xyz789",
                "number": "INC0002",
                "short_description": "CPU alert",
                "state": "2",
                "urgency": "3",
                "category": "hardware",
                "assigned_to": "Bob",
                "assignment_group": "",
                "sys_created_on": "2024-01-16 09:00:00"
              }]
            }
            """);

        var client = BuildClient();
        var result = await client.GetIncidentAsync("INC0002");

        result.Number.Should().Be("INC0002");
        result.AssignedTo.Should().Be("Bob");
    }

    [Fact]
    public async Task GetIncidentAsync_ReturnsCachedResult_OnSecondCall()
    {
        _handler.Enqueue(HttpStatusCode.OK, """
            {"result": [{"sys_id":"s1","number":"INC0003","short_description":"x",
              "state":"1","urgency":"1","category":"c","assigned_to":"","assignment_group":"",
              "sys_created_on":"2024-01-01 00:00:00"}]}
            """);

        var client = BuildClient();
        var first  = await client.GetIncidentAsync("INC0003");
        var second = await client.GetIncidentAsync("INC0003");

        _handler.RequestCount.Should().Be(1);  // second call served from cache
        second.Should().BeEquivalentTo(first);
    }

    [Fact]
    public async Task GetIncidentAsync_ThrowsEnterpriseApiException_WhenNotFound()
    {
        _handler.Enqueue(HttpStatusCode.OK, """{"result": []}""");
        var client = BuildClient();

        var act = () => client.GetIncidentAsync("INC9999");
        await act.Should().ThrowAsync<EnterpriseApiException>()
            .Where(e => e.StatusCode == 404);
    }

    [Fact]
    public async Task GetIncidentAsync_ThrowsEnterpriseApiException_On5xx()
    {
        _handler.Enqueue(HttpStatusCode.InternalServerError, "Server error");
        var client = BuildClient();

        var act = () => client.GetIncidentAsync("INC0005");
        await act.Should().ThrowAsync<EnterpriseApiException>()
            .Where(e => e.StatusCode == 500);
    }

    // ── UpdateIncidentAsync ──────────────────────────────────────────────────

    [Fact]
    public async Task UpdateIncidentAsync_UsesCachedSysId_Only2HttpCalls()
    {
        // Prime the cache
        _handler.Enqueue(HttpStatusCode.OK, """
            {"result": [{"sys_id":"sid01","number":"INC0010","short_description":"disk",
              "state":"1","urgency":"2","category":"storage","assigned_to":"","assignment_group":"",
              "sys_created_on":"2024-01-01 00:00:00"}]}
            """);

        _handler.Enqueue(HttpStatusCode.OK, """
            {"result": {"sys_id":"sid01","number":"INC0010","short_description":"disk",
              "state":"2","urgency":"2","category":"storage","assigned_to":"","assignment_group":"",
              "sys_created_on":"2024-01-01 00:00:00"}}
            """);

        var client = BuildClient();

        // First call caches the incident
        await client.GetIncidentAsync("INC0010");

        // Update uses cached sys_id — only 1 additional HTTP call (the PATCH)
        var result = await client.UpdateIncidentAsync("INC0010",
            new UpdateIncidentRequest { State = "2", WorkNotes = "Investigating" });

        _handler.RequestCount.Should().Be(2);  // 1 GET (cache) + 1 PATCH
        result.State.Should().Be("2");
    }

    [Fact]
    public async Task UpdateIncidentAsync_InvalidatesCacheAfterUpdate()
    {
        // GET for update
        _handler.Enqueue(HttpStatusCode.OK, """
            {"result": [{"sys_id":"sid02","number":"INC0011","short_description":"net",
              "state":"1","urgency":"1","category":"network","assigned_to":"","assignment_group":"",
              "sys_created_on":"2024-01-01 00:00:00"}]}
            """);
        // PATCH response
        _handler.Enqueue(HttpStatusCode.OK, """
            {"result": {"sys_id":"sid02","number":"INC0011","short_description":"net",
              "state":"6","urgency":"1","category":"network","assigned_to":"","assignment_group":"",
              "sys_created_on":"2024-01-01 00:00:00"}}
            """);
        // GET after update (cache was invalidated)
        _handler.Enqueue(HttpStatusCode.OK, """
            {"result": [{"sys_id":"sid02","number":"INC0011","short_description":"net",
              "state":"6","urgency":"1","category":"network","assigned_to":"","assignment_group":"",
              "sys_created_on":"2024-01-01 00:00:00"}]}
            """);

        var client = BuildClient();
        await client.UpdateIncidentAsync("INC0011", new UpdateIncidentRequest { State = "6" });
        await client.GetIncidentAsync("INC0011");

        _handler.RequestCount.Should().Be(3); // GET + PATCH + GET (cache invalidated)
    }

    public void Dispose() => _cache.Dispose();
}
