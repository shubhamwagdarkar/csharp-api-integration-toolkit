using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ApiToolkit.Models;

// ── Public API types ──────────────────────────────────────────────────────────

public sealed record PagerDutyIncident(
    string Id,
    int IncidentNumber,
    string Title,
    string Status,
    string Urgency,
    string CreatedAt,
    string Service,
    IReadOnlyList<string> AssignedTo);

public sealed record PagerDutyIncidentList(int Total, IReadOnlyList<PagerDutyIncident> Incidents);

public sealed record OnCallResult(
    string ScheduleId,
    string? OnCallUser,
    string? OnCallEmail,
    string? EscalationPolicy,
    string? Start,
    string? End);

// ── Internal deserialization DTOs ─────────────────────────────────────────────

internal sealed class PagerDutyIncidentDto
{
    [JsonProperty("id")]              public string Id { get; set; } = "";
    [JsonProperty("incident_number")] public int IncidentNumber { get; set; }
    [JsonProperty("title")]           public string Title { get; set; } = "";
    [JsonProperty("status")]          public string Status { get; set; } = "";
    [JsonProperty("urgency")]         public string Urgency { get; set; } = "";
    [JsonProperty("created_at")]      public string CreatedAt { get; set; } = "";
    [JsonProperty("service")]         public JObject? Service { get; set; }
    [JsonProperty("assignments")]     public List<JObject>? Assignments { get; set; }

    public PagerDutyIncident ToRecord()
    {
        var service = Service?["summary"]?.ToString() ?? "";
        var assigned = Assignments?
            .Select(a => a["assignee"]?["summary"]?.ToString() ?? "")
            .Where(s => s.Length > 0)
            .ToList() ?? [];
        return new PagerDutyIncident(Id, IncidentNumber, Title, Status, Urgency, CreatedAt, service, assigned);
    }
}

internal sealed class PagerDutyListResponse
{
    [JsonProperty("incidents")] public List<PagerDutyIncidentDto>? Incidents { get; set; }
}

internal sealed class PagerDutyIncidentResponse
{
    [JsonProperty("incident")] public PagerDutyIncidentDto? Incident { get; set; }
}

internal sealed class PagerDutyOnCallResponse
{
    [JsonProperty("oncalls")] public List<PagerDutyOnCallDto>? OnCalls { get; set; }
}

internal sealed class PagerDutyOnCallDto
{
    [JsonProperty("user")]              public JObject? User { get; set; }
    [JsonProperty("escalation_policy")] public JObject? EscalationPolicy { get; set; }
    [JsonProperty("start")]             public string? Start { get; set; }
    [JsonProperty("end")]               public string? End { get; set; }
}
