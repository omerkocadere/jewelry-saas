namespace KuyumSmart.Application.Platform.Dashboard;

/// <summary>
/// Dashboard statistics for SuperAdmin overview.
/// </summary>
public record DashboardStatisticsDto
{
    // ============================================================
    // Summary Statistics
    // ============================================================

    public int TotalTenants { get; init; }
    public int TotalUsers { get; init; }
    public int TotalStores { get; init; }
    public int TotalProducts { get; init; }

    // ============================================================
    // Growth Statistics (for summary cards)
    // ============================================================

    public int NewTenantsLast7Days { get; init; }
    public int NewTenantsLast30Days { get; init; }
    public int NewUsersLast7Days { get; init; }
    public int NewUsersLast30Days { get; init; }

    // ============================================================
    // Subscription Health (for SuperAdmin monitoring)
    // ============================================================

    /// <summary>Number of active subscriptions.</summary>
    public int ActiveSubscriptions { get; init; }

    /// <summary>Number of overdue subscriptions (grace period).</summary>
    public int OverdueSubscriptions { get; init; }

    /// <summary>Number of suspended subscriptions (read-only access).</summary>
    public int SuspendedSubscriptions { get; init; }

    /// <summary>Number of inactive subscriptions (payment-only access).</summary>
    public int InactiveSubscriptions { get; init; }

    // ============================================================
    // Subscription Plan Distribution
    // ============================================================

    /// <summary>Per-plan subscription counts (one entry per active plan).</summary>
    public IReadOnlyList<PlanCountDto> PlanCounts { get; init; } = [];

    // ============================================================
    // Chart Data
    // ============================================================

    /// <summary>Monthly tenant registration data for the last 12 months.</summary>
    public IReadOnlyList<MonthlyStatDto> MonthlyTenantRegistrations { get; init; } = [];

    /// <summary>Monthly user registration data for the last 12 months.</summary>
    public IReadOnlyList<MonthlyStatDto> MonthlyUserRegistrations { get; init; } = [];

    // ============================================================
    // Recent Activity
    // ============================================================

    /// <summary>Most recently created tenants (last 5).</summary>
    public IReadOnlyList<RecentTenantDto> RecentTenants { get; init; } = [];
}

/// <summary>
/// Monthly statistics for charts.
/// </summary>
public record MonthlyStatDto
{
    /// <summary>Month label (e.g., "Oca 2025").</summary>
    public string Month { get; init; } = string.Empty;

    /// <summary>Count for that month.</summary>
    public int Count { get; init; }
}

/// <summary>
/// Per-plan subscription count for dashboard charts.
/// </summary>
public record PlanCountDto
{
    public int PlanId { get; init; }
    public string PlanName { get; init; } = string.Empty;
    public int Count { get; init; }
}

/// <summary>
/// Recent tenant summary for dashboard list.
/// </summary>
public record RecentTenantDto
{
    public int Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public DateTimeOffset Created { get; init; }
    public int UserCount { get; init; }
    public int StoreCount { get; init; }
}
