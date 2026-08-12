namespace ApiToolkit.Configuration;

/// <summary>Top-level options for the enterprise API toolkit.</summary>
public sealed class ApiToolkitOptions
{
    public ServiceNowOptions ServiceNow { get; set; } = new();
    public JiraOptions Jira { get; set; } = new();
    public PagerDutyOptions PagerDuty { get; set; } = new();
    public ResilienceOptions Resilience { get; set; } = new();
    public CacheOptions Cache { get; set; } = new();
}

public sealed class ServiceNowOptions
{
    public string InstanceUrl { get; set; } = string.Empty;
    public string Username { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public int TimeoutSeconds { get; set; } = 30;
}

public sealed class JiraOptions
{
    public string Url { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Token { get; set; } = string.Empty;
    public int TimeoutSeconds { get; set; } = 30;
}

public sealed class PagerDutyOptions
{
    public string ApiKey { get; set; } = string.Empty;
    public int TimeoutSeconds { get; set; } = 30;
}

public sealed class ResilienceOptions
{
    /// <summary>Number of retry attempts for 5xx errors. Set to 0 to disable retries.</summary>
    public int MaxRetries { get; set; } = 3;
}

public sealed class CacheOptions
{
    /// <summary>How long to cache GET responses (seconds). Set to 0 to disable caching.</summary>
    public int TtlSeconds { get; set; } = 300;
}
