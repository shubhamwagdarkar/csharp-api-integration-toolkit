using System.Net;
using Xunit;
using ApiToolkit.Clients;
using ApiToolkit.Configuration;
using ApiToolkit.Exceptions;
using ApiToolkit.Tests.Helpers;
using FluentAssertions;
using Microsoft.Extensions.Caching.Memory;
using Polly;

namespace ApiToolkit.Tests.Clients;

public sealed class PagerDutyClientTests : IDisposable
{
    private readonly MockHttpMessageHandler _handler = new();
    private readonly IMemoryCache _cache;
    private readonly ApiToolkitOptions _options;

    public PagerDutyClientTests()
    {
        _cache = new MemoryCache(new MemoryCacheOptions());
        _options = new ApiToolkitOptions
        {
            PagerDuty = new PagerDutyOptions
            {
                ApiKey = "key-abc",
                TimeoutSeconds = 30
            },
            Cache = new CacheOptions { TtlSeconds = 60 },
            Resilience = new ResilienceOptions { MaxRetries = 0 }
        };
    }

    private PagerDutyClient BuildClient()
    {
        var httpClient = new HttpClient(_handler);
        return new PagerDutyClient(httpClient, _options, _cache, ResiliencePipeline<HttpResponseMessage>.Empty);
    }

    // ── ListIncidentsAsync ───────────────────────────────────────────────────

    [Fact]
    public async Task ListIncidentsAsync_ReturnsIncidentList_OnSuccess()
    {
        _handler.Enqueue(HttpStatusCode.OK, """
            {
              "incidents": [
                {
                  "id": "P1A2B3",
                  "title": "DB unreachable",
                  "status": "triggered",
                  "urgency": "high",
                  "html_url": "https://app.pagerduty.com/incidents/P1A2B3",
                  "created_at": "2024-01-15T10:00:00Z",
                  "service": { "summary": "Database Service" }
                }
              ]
            }
            """);

        var client = BuildClient();
        var result = await client.ListIncidentsAsync("triggered", 10);

        result.Total.Should().Be(1);
        result.Incidents.Should().HaveCount(1);
        result.Incidents[0].Id.Should().Be("P1A2B3");
        result.Incidents[0].Title.Should().Be("DB unreachable");
        result.Incidents[0].Urgency.Should().Be("high");
    }

    [Fact]
    public async Task ListIncidentsAsync_CachesResult_OnSecondCall()
    {
        _handler.Enqueue(HttpStatusCode.OK, """
            {"incidents":[{"id":"P100","title":"t","status":"triggered","urgency":"low",
              "html_url":"https://x","created_at":"2024-01-01T00:00:00Z","service":{"summary":"s"}}]}
            """);

        var client = BuildClient();
        var first  = await client.ListIncidentsAsync("triggered", 5);
        var second = await client.ListIncidentsAsync("triggered", 5);

        _handler.RequestCount.Should().Be(1);
        second.Should().BeEquivalentTo(first);
    }

    [Fact]
    public async Task ListIncidentsAsync_ThrowsEnterpriseApiException_On401()
    {
        _handler.Enqueue(HttpStatusCode.Unauthorized, """{"error":{"message":"Invalid API key"}}""");
        var client = BuildClient();

        var act = () => client.ListIncidentsAsync();
        await act.Should().ThrowAsync<EnterpriseApiException>()
            .Where(e => e.StatusCode == 401 && e.Platform == "PagerDuty");
    }

    // ── AcknowledgeIncidentAsync ─────────────────────────────────────────────

    [Fact]
    public async Task AcknowledgeIncidentAsync_ReturnsAcknowledgedIncident()
    {
        _handler.Enqueue(HttpStatusCode.OK, """
            {
              "incident": {
                "id": "P2C3D4",
                "title": "Network spike",
                "status": "acknowledged",
                "urgency": "high",
                "html_url": "https://app.pagerduty.com/incidents/P2C3D4",
                "created_at": "2024-01-15T11:00:00Z",
                "service": { "summary": "Network Monitor" }
              }
            }
            """);

        var client = BuildClient();
        var result = await client.AcknowledgeIncidentAsync("P2C3D4", "oncall@example.com");

        result.Id.Should().Be("P2C3D4");
        result.Status.Should().Be("acknowledged");
    }

    [Fact]
    public async Task AcknowledgeIncidentAsync_ThrowsEnterpriseApiException_On404()
    {
        _handler.Enqueue(HttpStatusCode.NotFound, """{"error":{"message":"Not found"}}""");
        var client = BuildClient();

        var act = () => client.AcknowledgeIncidentAsync("PNOTEXIST", "x@x.com");
        await act.Should().ThrowAsync<EnterpriseApiException>()
            .Where(e => e.StatusCode == 404);
    }

    // ── GetOnCallAsync ───────────────────────────────────────────────────────

    [Fact]
    public async Task GetOnCallAsync_ReturnsOnCallUser_WhenScheduleHasEntries()
    {
        _handler.Enqueue(HttpStatusCode.OK, """
            {
              "oncalls": [
                {
                  "user": { "summary": "Jane Doe", "email": "jane@example.com" },
                  "escalation_policy": { "summary": "Primary Escalation" },
                  "start": "2024-01-15T08:00:00Z",
                  "end": "2024-01-16T08:00:00Z"
                }
              ]
            }
            """);

        var client = BuildClient();
        var result = await client.GetOnCallAsync("SCHED001");

        result.ScheduleId.Should().Be("SCHED001");
        result.OnCallUser.Should().Be("Jane Doe");
        result.OnCallEmail.Should().Be("jane@example.com");
        result.EscalationPolicy.Should().Be("Primary Escalation");
    }

    [Fact]
    public async Task GetOnCallAsync_ReturnsEmptyResult_WhenNoEntries()
    {
        _handler.Enqueue(HttpStatusCode.OK, """{"oncalls":[]}""");
        var client = BuildClient();

        var result = await client.GetOnCallAsync("EMPTY_SCHED");

        result.ScheduleId.Should().Be("EMPTY_SCHED");
        result.OnCallUser.Should().BeNull();
        result.OnCallEmail.Should().BeNull();
    }

    [Fact]
    public async Task GetOnCallAsync_ThrowsEnterpriseApiException_On403()
    {
        _handler.Enqueue(HttpStatusCode.Forbidden, """{"error":{"message":"Forbidden"}}""");
        var client = BuildClient();

        var act = () => client.GetOnCallAsync("RESTRICTED");
        await act.Should().ThrowAsync<EnterpriseApiException>()
            .Where(e => e.StatusCode == 403);
    }

    public void Dispose() => _cache.Dispose();
}
