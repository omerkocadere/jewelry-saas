namespace KuyumSmart.Application.Common.Models;

/// <summary>How a part of the platform is doing: working, working on a fallback, or not working.</summary>
public enum HealthStatus
{
    Healthy,
    Degraded,
    Unhealthy,
}
