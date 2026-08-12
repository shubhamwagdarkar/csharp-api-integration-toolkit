using System.Net.Http.Headers;
using System.Text;
using ApiToolkit.Configuration;
using ApiToolkit.Exceptions;
using ApiToolkit.Models;
using ApiToolkit.Resilience;
using Microsoft.Extensions.Caching.Memory;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Polly;

namespace ApiToolkit.Clients;

/// <summary>
/// ServiceNow REST API v2 client with Polly retry and memory caching.
/// Inject via <see cref="IServiceNowClient"/> — never construct directly in production code.
/// </summary>
public sealed class ServiceNowClient : IServiceNowClient
{
    private readonly HttpClient _http;
    private readonly IMemoryCache _cache;
    private readonly string _baseUrl;
    private readonly TimeSpan _cacheTtl;
    private readonly ResiliencePipeline<HttpResponseMessage> _pipeline;

    public ServiceNowClient(HttpClient httpClient, ApiToolkitOptions options, IMemoryCache cache)
        : this(httpClient, options, cache, pipeline: null) { }

    internal ServiceNowClient(
        HttpClient httpClient,
        ApiToolkitOptions options,
        IMemoryCache cache,
        ResiliencePipeline<HttpResponseMessage>? pipeline)
    {
        _http = httpClient;
        _cache = cache;
        _baseUrl = options.ServiceNow.InstanceUrl.TrimEnd('/');
        _cacheTtl = TimeSpan.FromSeconds(options.Cache.TtlSeconds > 0 ? options.Cache.TtlSeconds : 300);
        _pipeline = pipeline ?? ResiliencePipelineFactory.Create(options.Resilience.MaxRetries);

        var creds = Convert.ToBase64String(
            Encoding.ASCII.GetBytes($"{options.ServiceNow.Username}:{options.ServiceNow.Password}"));
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", creds);
        _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        _http.Timeout = TimeSpan.FromSeconds(options.ServiceNow.TimeoutSeconds);
    }

    public async Task<SnowIncident> CreateIncidentAsync(CreateIncidentRequest request, CancellationToken ct = default)
    {
        var payload = new Dictionary<string, object?>
        {
            ["short_description"] = request.ShortDescription,
            ["urgency"] = request.Urgency.ToString(),
            ["category"] = request.Category,
        };
        if (!string.IsNullOrEmpty(request.AssignmentGroup))
            payload["assignment_group"] = request.AssignmentGroup;

        var response = await SendAsync(HttpMethod.Post,
            $"{_baseUrl}/api/now/v2/table/incident",
            JsonConvert.SerializeObject(payload), ct);

        await EnsureSuccessAsync(response, "create incident");
        var body = await response.Content.ReadAsStringAsync(ct);
        var dto = JObject.Parse(body)["result"]?.ToObject<SnowIncidentDto>()
            ?? throw new EnterpriseApiException("ServiceNow", "Empty result from create incident");
        return dto.ToRecord();
    }

    public async Task<SnowIncident> GetIncidentAsync(string number, CancellationToken ct = default)
    {
        var cacheKey = $"snow:incident:{number}";
        if (_cache.TryGetValue(cacheKey, out SnowIncident? cached))
            return cached!;

        var response = await SendAsync(HttpMethod.Get,
            $"{_baseUrl}/api/now/v2/table/incident?sysparm_query=number={Uri.EscapeDataString(number)}&sysparm_limit=1",
            body: null, ct);

        await EnsureSuccessAsync(response, $"get incident {number}");
        var content = await response.Content.ReadAsStringAsync(ct);
        var list = JsonConvert.DeserializeObject<SnowListResult>(content)?.Result;
        if (list is null || list.Count == 0)
            throw new EnterpriseApiException("ServiceNow", $"Incident {number} not found", 404);

        var incident = list[0].ToRecord();
        _cache.Set(cacheKey, incident, _cacheTtl);
        return incident;
    }

    public async Task<SnowIncident> UpdateIncidentAsync(string number, UpdateIncidentRequest request, CancellationToken ct = default)
    {
        var existing = await GetIncidentAsync(number, ct);

        var payload = new Dictionary<string, string?>();
        if (request.State is not null) payload["state"] = request.State;
        if (request.WorkNotes is not null) payload["work_notes"] = request.WorkNotes;

        var response = await SendAsync(HttpMethod.Patch,
            $"{_baseUrl}/api/now/v2/table/incident/{existing.SysId}",
            JsonConvert.SerializeObject(payload), ct);

        await EnsureSuccessAsync(response, $"update incident {number}");
        var body = await response.Content.ReadAsStringAsync(ct);
        var dto = JObject.Parse(body)["result"]?.ToObject<SnowIncidentDto>()
            ?? throw new EnterpriseApiException("ServiceNow", "Empty result from update incident");

        // Invalidate cache so next read reflects updated state
        _cache.Remove($"snow:incident:{number}");
        return dto.ToRecord();
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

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
                "ServiceNow",
                $"Failed to {operation}: HTTP {(int)response.StatusCode} — {body}",
                (int)response.StatusCode);
        }
    }
}
