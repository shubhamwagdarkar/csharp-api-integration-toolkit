using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ApiToolkit.Models;

// ── Public API types ──────────────────────────────────────────────────────────

public sealed record SnowIncident(
    string Number,
    string SysId,
    string State,
    string ShortDescription,
    string Urgency,
    string Category,
    string AssignedTo);

public sealed record CreateIncidentRequest(
    string ShortDescription,
    int Urgency = 2,
    string Category = "software",
    string AssignmentGroup = "");

public sealed record UpdateIncidentRequest(
    string? State = null,
    string? WorkNotes = null);

// ── Internal deserialization DTOs ─────────────────────────────────────────────

internal sealed class SnowIncidentDto
{
    [JsonProperty("number")]            public string Number { get; set; } = "";
    [JsonProperty("sys_id")]            public string SysId { get; set; } = "";
    [JsonProperty("state")]             public string State { get; set; } = "";
    [JsonProperty("short_description")] public string ShortDescription { get; set; } = "";
    [JsonProperty("urgency")]           public string Urgency { get; set; } = "";
    [JsonProperty("category")]          public string Category { get; set; } = "";
    [JsonProperty("assigned_to")]       public JToken? AssignedTo { get; set; }

    public string ResolvedAssignedTo => AssignedTo?.Type switch
    {
        JTokenType.Object => AssignedTo["display_value"]?.ToString() ?? "",
        JTokenType.String => AssignedTo.ToString(),
        _ => ""
    };

    public SnowIncident ToRecord() =>
        new(Number, SysId, State, ShortDescription, Urgency, Category, ResolvedAssignedTo);
}

internal sealed class SnowListResult
{
    [JsonProperty("result")] public List<SnowIncidentDto>? Result { get; set; }
}

internal sealed class SnowSingleResult
{
    [JsonProperty("result")] public SnowIncidentDto? Result { get; set; }
}
