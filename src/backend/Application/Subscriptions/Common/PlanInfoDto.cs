using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Application.Subscriptions.Common;

/// <summary>
/// Lightweight plan-info DTO (denormalized into other DTOs for the frontend).
/// </summary>
public sealed record PlanInfoDto
{
    public required int PlanId { get; init; }
    public required string PlanName { get; init; }
    public required TenantModules EnabledModules { get; init; }
    public required decimal PricePerSeat { get; init; }
}
