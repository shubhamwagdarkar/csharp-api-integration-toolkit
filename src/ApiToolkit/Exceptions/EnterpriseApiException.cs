namespace ApiToolkit.Exceptions;

/// <summary>
/// Thrown when an enterprise API call fails. Wraps HTTP errors, deserialization
/// failures, and not-found conditions into a single catchable exception type.
/// </summary>
public sealed class EnterpriseApiException : Exception
{
    /// <summary>The platform that threw the error (ServiceNow, Jira, PagerDuty).</summary>
    public string Platform { get; }

    /// <summary>HTTP status code, if the failure was an HTTP error.</summary>
    public int? StatusCode { get; }

    public EnterpriseApiException(string platform, string message, int? statusCode = null, Exception? inner = null)
        : base($"[{platform}] {message}", inner)
    {
        Platform = platform;
        StatusCode = statusCode;
    }
}
