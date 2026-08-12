using ApiToolkit.Models;

namespace ApiToolkit.Clients;

/// <summary>Typed client for the ServiceNow REST API v2.</summary>
public interface IServiceNowClient
{
    /// <summary>Creates a new ServiceNow incident.</summary>
    Task<SnowIncident> CreateIncidentAsync(CreateIncidentRequest request, CancellationToken ct = default);

    /// <summary>Gets a ServiceNow incident by its human-readable number (e.g. INC0000001).</summary>
    Task<SnowIncident> GetIncidentAsync(string number, CancellationToken ct = default);

    /// <summary>
    /// Updates a ServiceNow incident state and/or work notes.
    /// Resolves number → sys_id internally (uses cache when available).
    /// </summary>
    Task<SnowIncident> UpdateIncidentAsync(string number, UpdateIncidentRequest request, CancellationToken ct = default);
}
