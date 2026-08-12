using System.Net.Http.Headers;
using System.Text;
using ApiToolkit.Configuration;
using ApiToolkit.Exceptions;
using ApiToolkit.Models;
using ApiToolkit.Resilience;
using Microsoft.Extensions.Caching.Memory;
using Newtonsoft.Json;
using Polly;

namespace ApiToolkit.Clients;

/// <summary>
/// Jira Cloud REST API v3 client with Polly retry and memory caching.
/// Descriptions are formatted as Atlassian Document Format (ADF) automatically.
/// </summary>
public sealed class JiraClient : IJiraClient
{
    private readonly HttpClient _http;
    private readonly IMemoryCache _cache;
    private readonly string _baseUrl;
    private readonly TimeSpan _cacheTtl;
    private readonly ResiliencePipeline<HttpResponseMessage> _pipeline;

    public JiraClient(HttpClient httpClient, ApiToolkitOptions options, IMemoryCache cache)
        : this(httpClient, options, cache, pipeline: null) { }

    internal JiraClient(
        HttpClient httpClient,
        ApiToolkitOptions options,
        IMemoryCache cache,
        ResiliencePipeline<HttpResponseMessage>? pipeline)
    {
        _http = httpClient;
        _cache = cache;
        _baseUrl = $"{options.Jira.Url.TrimEnd('/')}/rest/api/3";
        _cacheTtl = TimeSpan.FromSeconds(options.Cache.TtlSeconds > 0 ? options.Cache.TtlSeconds : 300);
        _pipeline = pipeline ?? ResiliencePipelineFactory.Create(options.Resilience.MaxRetries);

        var creds = Convert.ToBase64String(
            Encoding.ASCII.GetBytes($"{options.Jira.Email}:{options.Jira.Token}"));
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", creds);
        _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        _http.Timeout = TimeSpan.FromSeconds(options.Jira.TimeoutSeconds);
    }

    public async Task<JiraSearchResult> SearchIssuesAsync(string jql, int maxResults = 10, CancellationToken ct = default)
    {
        var payload = new
        {
            jql,
            maxResults,
            fields = new[] { "summary", "status", "assignee", "priority", "issuetype" }
        };

        var response = await SendAsync(HttpMethod.Post,
            $"{_baseUrl}/issue/search",
            JsonConvert.SerializeObject(payload), ct);

        await EnsureSuccessAsync(response, "search issues");
        var body = await response.Content.ReadAsStringAsync(ct);
        var dto = JsonConvert.DeserializeObject<JiraSearchResponse>(body)
            ?? throw new EnterpriseApiException("Jira", "Failed to deserialize search response");

        var issues = (dto.Issues ?? []).Select(i => i.ToRecord()).ToList();
        return new JiraSearchResult(dto.Total, issues);
    }

    public async Task<JiraIssue> GetIssueAsync(string issueKey, CancellationToken ct = default)
    {
        var cacheKey = $"jira:issue:{issueKey}";
        if (_cache.TryGetValue(cacheKey, out JiraIssue? cached))
            return cached!;

        var response = await SendAsync(HttpMethod.Get,
            $"{_baseUrl}/issue/{Uri.EscapeDataString(issueKey)}",
            body: null, ct);

        await EnsureSuccessAsync(response, $"get issue {issueKey}");
        var body = await response.Content.ReadAsStringAsync(ct);
        var dto = JsonConvert.DeserializeObject<JiraIssueDto>(body)
            ?? throw new EnterpriseApiException("Jira", $"Empty response for issue {issueKey}");

        var issue = dto.ToRecord();
        _cache.Set(cacheKey, issue, _cacheTtl);
        return issue;
    }

    public async Task<JiraCreatedIssue> CreateIssueAsync(CreateIssueRequest request, CancellationToken ct = default)
    {
        var descriptionText = string.IsNullOrEmpty(request.Description) ? request.Summary : request.Description;
        var payload = new
        {
            fields = new
            {
                project = new { key = request.ProjectKey },
                summary = request.Summary,
                issuetype = new { name = request.IssueType },
                description = BuildAdfDocument(descriptionText),
            }
        };

        var response = await SendAsync(HttpMethod.Post,
            $"{_baseUrl}/issue",
            JsonConvert.SerializeObject(payload), ct);

        await EnsureSuccessAsync(response, "create issue");
        var body = await response.Content.ReadAsStringAsync(ct);
        var dto = JsonConvert.DeserializeObject<JiraCreatedIssueDto>(body)
            ?? throw new EnterpriseApiException("Jira", "Empty result from create issue");

        return new JiraCreatedIssue(dto.Key, dto.Id, dto.Self, request.Summary, request.IssueType);
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    /// <summary>
    /// Wraps plain text in Atlassian Document Format (ADF).
    /// Jira Cloud REST v3 rejects plain strings for description fields.
    /// </summary>
    private static object BuildAdfDocument(string text) => new
    {
        type = "doc",
        version = 1,
        content = new[]
        {
            new
            {
                type = "paragraph",
                content = new[] { new { type = "text", text } }
            }
        }
    };

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, string? body, CancellationToken ct)
    {
        return await _pipeline.ExecuteAsync(async cancellationToken =>
        {
            var req = new HttpRequestMessage(method, url);
            if (body is not null)
                req.Content = new StringContent(body, Encoding.UTF8, "application/json");
            return await _http.SendAsync(req, cancellationToken);
        }, ct);
    }

    private static async Task EnsureSuccessAsync(HttpResponseMessage response, string operation)
    {
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync();
            throw new EnterpriseApiException(
                "Jira",
                $"Failed to {operation}: HTTP {(int)response.StatusCode} — {body}",
                (int)response.StatusCode);
        }
    }
}
