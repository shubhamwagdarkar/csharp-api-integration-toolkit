using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ApiToolkit.Models;

// ── Public API types ──────────────────────────────────────────────────────────

public sealed record JiraIssue(
    string Key,
    string Summary,
    string Status,
    string Assignee,
    string Priority,
    string IssueType,
    string Description,
    string Created,
    string Updated);

public sealed record JiraSearchResult(int Total, IReadOnlyList<JiraIssue> Issues);

public sealed record JiraCreatedIssue(string Key, string Id, string Url, string Summary, string IssueType);

public sealed record CreateIssueRequest(
    string ProjectKey,
    string Summary,
    string Description = "",
    string IssueType = "Story");

// ── Internal deserialization DTOs ─────────────────────────────────────────────

internal sealed class JiraIssueDto
{
    [JsonProperty("key")] public string Key { get; set; } = "";
    [JsonProperty("fields")] public JiraFieldsDto? Fields { get; set; }

    public JiraIssue ToRecord()
    {
        var f = Fields ?? new JiraFieldsDto();
        return new JiraIssue(
            Key: Key,
            Summary: f.Summary ?? "",
            Status: f.Status?["name"]?.ToString() ?? "",
            Assignee: f.Assignee?["displayName"]?.ToString() ?? "Unassigned",
            Priority: f.Priority?["name"]?.ToString() ?? "Medium",
            IssueType: f.IssueType?["name"]?.ToString() ?? "",
            Description: f.Description?.ToString() ?? "",
            Created: f.Created ?? "",
            Updated: f.Updated ?? "");
    }
}

internal sealed class JiraFieldsDto
{
    [JsonProperty("summary")]     public string? Summary { get; set; }
    [JsonProperty("status")]      public JObject? Status { get; set; }
    [JsonProperty("assignee")]    public JObject? Assignee { get; set; }
    [JsonProperty("priority")]    public JObject? Priority { get; set; }
    [JsonProperty("issuetype")]   public JObject? IssueType { get; set; }
    [JsonProperty("description")] public JToken? Description { get; set; }
    [JsonProperty("created")]     public string? Created { get; set; }
    [JsonProperty("updated")]     public string? Updated { get; set; }
}

internal sealed class JiraSearchResponse
{
    [JsonProperty("total")]  public int Total { get; set; }
    [JsonProperty("issues")] public List<JiraIssueDto>? Issues { get; set; }
}

internal sealed class JiraCreatedIssueDto
{
    [JsonProperty("key")]  public string Key { get; set; } = "";
    [JsonProperty("id")]   public string Id { get; set; } = "";
    [JsonProperty("self")] public string Self { get; set; } = "";
}
