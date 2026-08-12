using ApiToolkit.Models;

namespace ApiToolkit.Clients;

/// <summary>Typed client for the Jira Cloud REST API v3.</summary>
public interface IJiraClient
{
    /// <summary>Searches Jira issues using JQL (Jira Query Language).</summary>
    Task<JiraSearchResult> SearchIssuesAsync(string jql, int maxResults = 10, CancellationToken ct = default);

    /// <summary>Gets full details of a Jira issue by key (e.g. OPS-123).</summary>
    Task<JiraIssue> GetIssueAsync(string issueKey, CancellationToken ct = default);

    /// <summary>Creates a new Jira issue with an ADF-formatted description.</summary>
    Task<JiraCreatedIssue> CreateIssueAsync(CreateIssueRequest request, CancellationToken ct = default);
}
