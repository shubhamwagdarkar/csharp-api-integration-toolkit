using ApiToolkit.Models;

namespace ApiToolkit.Clients;

/// <summary>Typed client for the PagerDuty REST API v2.</summary>
public interface IPagerDutyClient
{
    /// <summary>Lists PagerDuty incidents filtered by status.</summary>
    Task<PagerDutyIncidentList> ListIncidentsAsync(string status = "triggered", int limit = 10, CancellationToken ct = default);

    /// <summary>Acknowledges a PagerDuty incident on behalf of a user.</summary>
    Task<PagerDutyIncident> AcknowledgeIncidentAsync(string incidentId, string fromEmail, CancellationToken ct = default);

    /// <summary>Gets the current on-call user for a PagerDuty schedule.</summary>
    Task<OnCallResult> GetOnCallAsync(string scheduleId, CancellationToken ct = default);
}
