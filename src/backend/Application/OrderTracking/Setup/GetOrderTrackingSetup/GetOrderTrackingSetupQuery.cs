using KuyumSmart.Application.Common.Options;
using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Domain.Marketplace;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Setup.GetOrderTrackingSetup;

/// <summary>
/// What the panel's forms and its settings screen choose from: kinds with their groups, the production stages, the
/// variant mappings, the tenant's ready-made choices, and where the web-shop sync stands.
/// </summary>
public sealed record GetOrderTrackingSetupQuery : IQuery<OrderTrackingSetupDto>, ITenantScoped;

internal sealed class GetOrderTrackingSetupQueryHandler(
    IApplicationDbContext context,
    TimeProvider timeProvider,
    IOptions<DhlExportOptions> dhlOptions
) : IQueryHandler<GetOrderTrackingSetupQuery, OrderTrackingSetupDto>
{
    public async Task<Result<OrderTrackingSetupDto>> Handle(
        GetOrderTrackingSetupQuery request,
        CancellationToken cancellationToken
    )
    {
        var groups = await context
            .OrderProductGroups.AsNoTracking()
            .OrderBy(g => g.SortOrder)
            .ThenBy(g => g.Name)
            .Select(g => new ProductGroupDto(g.Id, g.KindId, g.Name, g.SortOrder))
            .ToListAsync(cancellationToken);
        var kinds = await context
            .OrderProductKinds.AsNoTracking()
            .OrderBy(k => k.SortOrder)
            .ThenBy(k => k.Name)
            .Select(k => new
            {
                k.Id,
                k.Name,
                k.SortOrder,
            })
            .ToListAsync(cancellationToken);
        var stages = await context
            .ProductionStages.AsNoTracking()
            // Alphabetical, as the database's Turkish collation sorts — the tenant has no order of its own to give
            // them.
            .OrderBy(s => s.Name)
            .ThenBy(s => s.Id)
            .Select(s => new ProductionStageDto(s.Id, s.Name, s.SortOrder, s.Color, s.IsActive))
            .ToListAsync(cancellationToken);

        // A tenant that never chose a cancel reason starts with the defaults — a cancel is picked from the list.
        await OrderChoiceStore.EnsureCancelReasonsAsync(context, cancellationToken);
        var cancelReasons = await context
            .OrderCancelReasons.AsNoTracking()
            .OrderBy(r => r.Name)
            .ThenBy(r => r.Id)
            .Select(r => new OrderChoiceDto(r.Id, r.Name, r.IsActive))
            .ToListAsync(cancellationToken);
        var paymentNotes = await context
            .OrderPaymentNotes.AsNoTracking()
            .OrderBy(n => n.Name)
            .ThenBy(n => n.Id)
            .Select(n => new OrderChoiceDto(n.Id, n.Name, n.IsActive))
            .ToListAsync(cancellationToken);

        // How many products carry each variant type — read off the catalogue's variants, a few hundred rows at most.
        var variantNames = await context
            .OrderCatalogProducts.AsNoTracking()
            .Select(p => p.Variants)
            .ToListAsync(cancellationToken);
        var productCounts = variantNames
            .SelectMany(variants => variants.Select(v => v.Name).Distinct())
            .GroupBy(name => name, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
        var mappings = await context
            .VariantFieldMappings.AsNoTracking()
            .OrderBy(m => m.VariantTypeName)
            .ToListAsync(cancellationToken);

        var settings = await context.OrderTrackingSettings.AsNoTracking().FirstOrDefaultAsync(cancellationToken);
        var connected = await context.MarketplaceConnections.AnyAsync(
            c => c.Channel == MarketplaceChannel.Ikas,
            cancellationToken
        );

        // Before the first sync there is no row: the dates are the ones it will start from.
        var importFrom =
            settings?.ImportFrom ?? timeProvider.GetUtcNow() - OrderTrackingSettingsStore.DefaultImportWindow;

        return new OrderTrackingSetupDto(
            [
                .. kinds.Select(k => new ProductKindDto(
                    k.Id,
                    k.Name,
                    k.SortOrder,
                    [.. groups.Where(g => g.KindId == k.Id)]
                )),
            ],
            stages,
            [
                .. mappings.Select(m => new VariantMappingDto(
                    m.Id,
                    m.VariantTypeName,
                    m.Field,
                    productCounts.GetValueOrDefault(m.VariantTypeName)
                )),
            ],
            new OrderTrackingStatusDto(
                connected,
                DateOnly.FromDateTime(importFrom.AtTenant().DateTime),
                settings?.OrdersCheckedUntil,
                settings?.CatalogSyncedAt,
                settings?.ConnectionRefusedAt
            ),
            new OrderChoicesDto(
                settings?.PlatingChoices ?? [],
                settings?.OrderNoteChoices ?? [],
                cancelReasons,
                paymentNotes,
                settings?.DuplicateWindowDays ?? OrderTrackingSettings.DefaultDuplicateWindowDays
            ),
            TrackedOrder.SystemCancelReasons,
            new DhlExportSetupDto(
                settings?.DhlExportOn ?? false,
                dhlOptions.Value.LastRefusedShipDay,
                dhlOptions.Value.MatchWindowDays
            )
        );
    }
}
