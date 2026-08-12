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

public sealed class JiraClientTests : IDisposable
{
    private readonly MockHttpMessageHandler _handler = new();
    private readonly IMemoryCache _cache;
    private readonly ApiToolkitOptions _options;

    public JiraClientTests()
    {
        _cache = new MemoryCache(new MemoryCacheOptions());
        _options = new ApiToolkitOptions
        {
            Jira = new JiraOptions
            {
                Url = "https://myorg.atlassian.net",
                Email = "user@example.com",
                Token = "token123",
                TimeoutSeconds = 30
            },
            Cache = new CacheOptions { TtlSeconds = 60 },
            Resilience = new ResilienceOptions { MaxRetries = 0 }
        };
    }

    private JiraClient BuildClient()
    {
        var httpClient = new HttpClient(_handler);
        return new JiraClient(httpClient, _options, _cache, ResiliencePipeline<HttpResponseMessage>.Empty);
    }

    // ── SearchIssuesAsync ────────────────────────────────────────────────────

    [Fact]
    public async Task SearchIssuesAsync_ReturnsIssues_OnSuccess()
    {
        _handler.Enqueue(HttpStatusCode.OK, """
            {
              "total": 2,
              "issues": [
                {
                  "key": "PROJ-1",
                  "fields": {
                    "summary": "Bug #1",
                    "status": { "name": "Open" },
                    "assignee": { "displayName": "Alice" },
                    "priority": { "name": "High" },
                    "issuetype": { "name": "Bug" }
                  }
                },
                {
                  "key": "PROJ-2",
                  "fields": {
                    "summary": "Bug #2",
                    "status": { "name": "In Progress" },
                    "assignee": null,
                    "priority": null,
                    "issuetype": { "name": "Story" }
                  }
                }
              ]
            }
            """);

        var client = BuildClient();
        var result = await client.SearchIssuesAsync("project = PROJ");

        result.Total.Should().Be(2);
        result.Issues.Should().HaveCount(2);
        result.Issues[0].Key.Should().Be("PROJ-1");
        result.Issues[0].Assignee.Should().Be("Alice");
        result.Issues[1].Priority.Should().Be("Medium"); // null priority → "Medium" default
    }

    [Fact]
    public async Task SearchIssuesAsync_ThrowsEnterpriseApiException_On400()
    {
        _handler.Enqueue(HttpStatusCode.BadRequest, """{"errorMessages":["Invalid JQL"]}""");
        var client = BuildClient();

        var act = () => client.SearchIssuesAsync("INVALID JQL !!!");
        await act.Should().ThrowAsync<EnterpriseApiException>()
            .Where(e => e.StatusCode == 400 && e.Platform == "Jira");
    }

    // ── GetIssueAsync ────────────────────────────────────────────────────────

    [Fact]
    public async Task GetIssueAsync_ReturnsIssue_OnSuccess()
    {
        _handler.Enqueue(HttpStatusCode.OK, """
            {
              "key": "PROJ-10",
              "fields": {
                "summary": "Login is broken",
                "status": { "name": "To Do" },
                "assignee": { "displayName": "Bob" },
                "priority": { "name": "Critical" },
                "issuetype": { "name": "Bug" }
              }
            }
            """);

        var client = BuildClient();
        var issue = await client.GetIssueAsync("PROJ-10");

        issue.Key.Should().Be("PROJ-10");
        issue.Summary.Should().Be("Login is broken");
        issue.Assignee.Should().Be("Bob");
        issue.Priority.Should().Be("Critical");
    }

    [Fact]
    public async Task GetIssueAsync_CachesResult_OnSecondCall()
    {
        _handler.Enqueue(HttpStatusCode.OK, """
            {
              "key": "PROJ-20",
              "fields": {
                "summary": "Cached issue",
                "status": { "name": "Done" },
                "assignee": null,
                "priority": { "name": "Low" },
                "issuetype": { "name": "Task" }
              }
            }
            """);

        var client = BuildClient();
        var first  = await client.GetIssueAsync("PROJ-20");
        var second = await client.GetIssueAsync("PROJ-20");

        _handler.RequestCount.Should().Be(1);
        second.Should().BeEquivalentTo(first);
    }

    [Fact]
    public async Task GetIssueAsync_ThrowsEnterpriseApiException_On404()
    {
        _handler.Enqueue(HttpStatusCode.NotFound, """{"errorMessages":["Issue not found"]}""");
        var client = BuildClient();

        var act = () => client.GetIssueAsync("PROJ-9999");
        await act.Should().ThrowAsync<EnterpriseApiException>()
            .Where(e => e.StatusCode == 404);
    }

    // ── CreateIssueAsync ─────────────────────────────────────────────────────

    [Fact]
    public async Task CreateIssueAsync_ReturnsCreatedIssue_OnSuccess()
    {
        _handler.Enqueue(HttpStatusCode.Created, """
            {
              "id": "10001",
              "key": "PROJ-42",
              "self": "https://myorg.atlassian.net/rest/api/3/issue/10001"
            }
            """);

        var client = BuildClient();
        var result = await client.CreateIssueAsync(new CreateIssueRequest(
            "PROJ", "New feature request", "Detailed description", "Story"));

        result.Key.Should().Be("PROJ-42");
        result.Id.Should().Be("10001");
        result.Summary.Should().Be("New feature request");
        result.IssueType.Should().Be("Story");
    }

    [Fact]
    public async Task CreateIssueAsync_UsesDescriptionAsSummaryWhenDescriptionIsEmpty()
    {
        _handler.Enqueue(HttpStatusCode.Created, """
            {"id":"10002","key":"PROJ-43","self":"https://x/10002"}
            """);

        var client = BuildClient();
        // Description is empty — ADF should wrap the Summary text instead
        var result = await client.CreateIssueAsync(new CreateIssueRequest(
            "PROJ", "Only summary", "", "Bug"));

        result.Key.Should().Be("PROJ-43");
        _handler.RequestCount.Should().Be(1);
    }

    [Fact]
    public async Task CreateIssueAsync_ThrowsEnterpriseApiException_On400()
    {
        _handler.Enqueue(HttpStatusCode.BadRequest, """{"errors":{"project":"Required"}}""");
        var client = BuildClient();

        var act = () => client.CreateIssueAsync(new CreateIssueRequest("", "x", "", "Bug"));
        await act.Should().ThrowAsync<EnterpriseApiException>()
            .Where(e => e.StatusCode == 400);
    }

    public void Dispose() => _cache.Dispose();
}
