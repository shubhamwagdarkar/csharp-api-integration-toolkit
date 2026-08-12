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

/// <summary>PagerDuty REST API v2 client with Polly retry and memory caching.</summary>
public sealed class PagerDutyClient : IPagerDutyClient
{
    private const string BaseUrl = "https://api.pagerduty.com";

    private readonly HttpClient _http;
    private readonly IMemoryCache _cache;
    private readonly TimeSpan _cacheTtl;
    private readonly ResiliencePipeline<HttpResponseMessage> _pipeline;

    public PagerDutyClient(HttpClient httpClient, ApiToolkitOptions options, IMemoryCache cache)
        : this(httpClient, options, cache, pipeline: null) { }

    internal PagerDutyClient(
        HttpClient httpClient,
        ApiToolkitOptions options,
        IMemoryCache cache,
        ResiliencePipeline<HttpResponseMessage>? pipeline)
    {
        _http = httpClient;
        _cache = cache;
        _cacheTtl = TimeSpan.FromSeconds(options.Cache.TtlSeconds > 0 ? options.Cache.TtlSeconds : 300);
        _pipeline = pipeline ?? ResiliencePipelineFactory.Create(options.Resilience.MaxRetries);

        _http.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Token", $"token={options.PagerDuty.ApiKey}");
        _http.DefaultRequestHeaders.Accept.Add(
            new MediaTypeWithQualityHeaderValue("application/vnd.pagerduty+json", 1.0)
            { Parameters = { new NameValueHeaderValue("version", "\"2\"") } });
        _http.Timeout = TimeSpan.FromSeconds(options.PagerDuty.TimeoutSeconds);
    }

    public async Task<PagerDutyIncidentList> ListIncidentsAsync(
        string status = "triggered", int limit = 10, CancellationToken ct = default)
    {
        var cacheKey = $"pd:incidents:{status}:{limit}";
        if (_cache.TryGetValue(cacheKey, out PagerDutyIncidentList? cached))
            return cached!;

        var url = $"{BaseUrl}/incidents?statuses[]={Uri.EscapeDataString(status)}&limit={limit}&sort_by=created_at:desc";
        var response = await SendAsync(HttpMethod.Get, url, body: null, fromEmail: null, ct);

        await EnsureSuccessAsync(response, "list incidents");
        var body = await response.Content.ReadAsStringAsync(ct);
        var dto = JsonConvert.DeserializeObject<PagerDutyListResponse>(body)
            ?? throw new EnterpriseApiException("PagerDuty", "Failed to deserialize incident list");

        var incidents = (dto.Incidents ?? []).Select(i => i.ToRecord()).ToList();
        var result = new PagerDutyIncidentList(incidents.Count, incidents);
        _cache.Set(cacheKey, result, _cacheTtl);
        return result;
    }

    public async Task<PagerDutyIncident> AcknowledgeIncidentAsync(
        string incidentId, string fromEmail, CancellationToken ct = default)
    {
        var payload = new
        {
            incident = new { type = "incident_reference", status = "acknowledged" }
        };

        var response = await SendAsync(HttpMethod.Put,
            $"{BaseUrl}/incidents/{Uri.EscapeDataString(incidentId)}",
            JsonConvert.SerializeObject(payload), fromEmail, ct);

        await EnsureSuccessAsync(response, $"acknowledge incident {incidentId}");
        var body = await response.Content.ReadAsStringAsync(ct);
        var dto = JsonConvert.DeserializeObject<PagerDutyIncidentResponse>(body)?.Incident
            ?? throw new EnterpriseApiException("PagerDuty", "Empty result from acknowledge incident");

        return dto.ToRecord();
    }

    public async Task<OnCallResult> GetOnCallAsync(string scheduleId, CancellationToken ct = default)
    {
        var url = $"{BaseUrl}/oncalls?schedule_ids[]={Uri.EscapeDataString(scheduleId)}&limit=1";
        var response = await SendAsync(HttpMethod.Get, url, body: null, fromEmail: null, ct);

        await EnsureSuccessAsync(response, $"get on-call for schedule {scheduleId}");
        var body = await response.Content.ReadAsStringAsync(ct);
        var dto = JsonConvert.DeserializeObject<PagerDutyOnCallResponse>(body)
            ?? throw new EnterpriseApiException("PagerDuty", "Failed to deserialize on-call response");

        var oncalls = dto.OnCalls ?? [];
        if (oncalls.Count == 0)
            return new OnCallResult(scheduleId, null, null, null, null, null);

        var entry = oncalls[0];
        return new OnCallResult(
            ScheduleId: scheduleId,
            OnCallUser: entry.User?["summary"]?.ToString(),
            OnCallEmail: entry.User?["email"]?.ToString(),
            EscalationPolicy: entry.EscalationPolicy?["summary"]?.ToString(),
            Start: entry.Start,
            End: entry.End);
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    private async Task<HttpResponseMessage> SendAsync(
        HttpMethod method, string url, string? body, string? fromEmail, CancellationToken ct)
    {
        return await _pipeline.ExecuteAsync(async cancellationToken =>
        {
            var req = new HttpRequestMessage(method, url);
            if (body is not null)
                req.Content = new StringContent(body, Encoding.UTF8, "application/json");
            if (fromEmail is not null)
                req.Headers.TryAddWithoutValidation("From", fromEmail);
            return await _http.SendAsync(req, cancellationToken);
        }, ct);
    }

    private static async Task EnsureSuccessAsync(HttpResponseMessage response, string operation)
    {
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync();
            throw new EnterpriseApiException(
                "PagerDuty",
                $"Failed to {operation}: HTTP {(int)response.StatusCode} — {body}",
                (int)response.StatusCode);
        }
    }
}
