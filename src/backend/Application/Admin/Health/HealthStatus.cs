namespace KuyumSmart.Application.Admin.Health;

/// <summary>
/// System health status values.
/// </summary>
public enum HealthStatus
{
    /// <summary>
    /// All systems are operational and healthy.
    /// </summary>
    Healthy,

    /// <summary>
    /// System is operational but with degraded performance or stale data.
    /// </summary>
    Degraded,

    /// <summary>
    /// System is experiencing critical issues.
    /// </summary>
    Unhealthy,
}
