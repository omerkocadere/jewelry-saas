namespace KuyumSmart.Application.Admin.Dashboard;

/// <summary>
/// Dashboard statistics for SuperAdmin overview.
/// </summary>
public record DashboardStatisticsDto
{
    // ============================================================
    // Summary Statistics
    // ============================================================

    /// <summary>Total number of tenants in the system.</summary>
    public int TotalTenants { get; init; }

    /// <summary>Number of active tenants.</summary>
    public int ActiveTenants { get; init; }

    /// <summary>Number of inactive tenants.</summary>
    public int InactiveTenants { get; init; }

    /// <summary>Total number of users across all tenants.</summary>
    public int TotalUsers { get; init; }

    /// <summary>Total number of stores across all tenants.</summary>
    public int TotalStores { get; init; }

    /// <summary>Total number of products across all tenants.</summary>
    public int TotalProducts { get; init; }

    // ============================================================
    // Growth Statistics (for summary cards)
    // ============================================================

    /// <summary>New tenants registered in the last 7 days.</summary>
    public int NewTenantsLast7Days { get; init; }

    /// <summary>New tenants registered in the last 30 days.</summary>
    public int NewTenantsLast30Days { get; init; }

    /// <summary>New users registered in the last 7 days.</summary>
    public int NewUsersLast7Days { get; init; }

    /// <summary>New users registered in the last 30 days.</summary>
    public int NewUsersLast30Days { get; init; }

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
/// Recent tenant summary for dashboard list.
/// </summary>
public record RecentTenantDto
{
    public int Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public bool IsActive { get; init; }
    public DateTimeOffset Created { get; init; }
    public int UserCount { get; init; }
    public int StoreCount { get; init; }
}
