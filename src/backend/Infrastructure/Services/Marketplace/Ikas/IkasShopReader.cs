using KuyumSmart.Application.Common.Interfaces.OrderTracking;
using KuyumSmart.Application.Marketplace.Ikas.Common;
using KuyumSmart.Domain.Marketplace;

namespace KuyumSmart.Infrastructure.Services.Marketplace.Ikas;

/// <summary>
/// The order-tracking panel's reads of a shop's ikas store, over the same wire as the online orders
/// (<see cref="IkasAdminApi"/>: the cached token, the call budget, one retry for an expired token and none for anything
/// else). Shapes ikas's answers into <see cref="IIkasShopReader"/>'s records; deciding what they mean for an order is the
/// Application's.
/// </summary>
internal sealed class IkasShopReader(IkasAdminApi api) : IIkasShopReader
{
    /// <summary>ikas's largest page.</summary>
    private const int PageLimit = IkasVariables.PageLimit;

    public async Task<Result<string>> GetMerchantIdAsync(
        IkasCredentials credentials,
        CancellationToken cancellationToken
    )
    {
        var result = await api.QueryAsync<MerchantData>(
            credentials,
            IkasShopDocuments.Merchant,
            new { },
            "getMerchant",
            cancellationToken
        );
        if (result.IsFailure)
            return Result.Failure<string>(result.Error);

        return result.Value.GetMerchant?.Id.TrimToNull() is { } id
            ? id
            : Result.Failure<string>(MarketplaceErrors.RequestRejected);
    }

    public async Task<Result<IReadOnlyList<IkasCatalogProduct>>> ListProductsAsync(
        IkasCredentials credentials,
        CancellationToken cancellationToken
    )
    {
        var optionSets = await api.QueryAsync<ListOptionSetData>(
            credentials,
            IkasShopDocuments.ListOptionSets,
            new { },
            "listOptionSets",
            cancellationToken
        );
        if (optionSets.IsFailure)
            return Result.Failure<IReadOnlyList<IkasCatalogProduct>>(optionSets.Error);

        // A set's first text option is what the store asks the customer to write.
        var prompts = (optionSets.Value.ListProductOptionSet ?? [])
            .Select(set =>
                (
                    set.Id,
                    Prompt: (set.Options ?? [])
                        .Where(o => o.Type == "TEXT")
                        .OrderBy(o => o.Order ?? 0)
                        .Select(o => o.Name.TrimToNull())
                        .FirstOrDefault(name => name is not null)
                )
            )
            .Where(set => set.Prompt is not null)
            .ToDictionary(set => set.Id, set => set.Prompt!);

        var products = new List<IkasCatalogProduct>();
        var page = 0;
        bool anotherPage;
        do
        {
            page++;
            var result = await api.QueryAsync<ListProductData>(
                credentials,
                IkasShopDocuments.ListProducts,
                new { pagination = new { page, limit = PageLimit } },
                "listProducts",
                cancellationToken
            );
            if (result.IsFailure)
                return Result.Failure<IReadOnlyList<IkasCatalogProduct>>(result.Error);

            var read = result.Value.ListProduct?.Data ?? [];
            products.AddRange(read.Select(p => ToProduct(p, prompts)));

            var total = result.Value.ListProduct?.Count ?? 0;
            anotherPage = read.Count >= PageLimit && products.Count < total;
        } while (anotherPage);

        return products;
    }

    public async Task<Result<IReadOnlyList<IkasTrackedOrder>>> ListOrdersChangedSinceAsync(
        IkasCredentials credentials,
        DateTimeOffset since,
        CancellationToken cancellationToken
    )
    {
        var orders = new List<IkasTrackedOrder>();
        var page = 0;
        bool anotherPage;
        do
        {
            page++;
            var result = await api.QueryAsync<ListTrackedOrderData>(
                credentials,
                IkasShopDocuments.ListTrackedOrders,
                new
                {
                    pagination = new { page, limit = PageLimit },
                    updatedAt = new { gte = since.ToUnixTimeMilliseconds() },
                    sort = "-orderedAt",
                },
                "listTrackedOrders",
                cancellationToken
            );
            if (result.IsFailure)
                return Result.Failure<IReadOnlyList<IkasTrackedOrder>>(result.Error);

            var read = result.Value.ListOrder?.Data ?? [];
            orders.AddRange(read.Select(ToOrder));

            var total = result.Value.ListOrder?.Count ?? 0;
            anotherPage = read.Count >= PageLimit && orders.Count < total;
        } while (anotherPage);

        // A page boundary can move while the pages are read (an order changing mid-read); the same order is taken once.
        return orders.DistinctBy(o => o.Id).ToList();
    }

    private static IkasCatalogProduct ToProduct(WireProduct product, IReadOnlyDictionary<string, string> prompts)
    {
        var variants = (product.Variants ?? []).Where(v => v.Deleted != true).ToList();
        var active = variants.Where(v => v.IsActive != false).ToList();

        // Variant types in the order the store lists them, each value once.
        var types = new List<IkasVariantType>();
        foreach (var value in variants.SelectMany(v => v.VariantValues ?? []))
        {
            if (
                value.VariantTypeName.TrimToNull() is not { } type
                || value.VariantValueName.TrimToNull() is not { } name
            )
                continue;
            var index = types.FindIndex(t => t.TypeName == type);
            if (index < 0)
                types.Add(new IkasVariantType(type, [name]));
            else if (!types[index].Values.Contains(name))
                types[index] = types[index] with { Values = [.. types[index].Values, name] };
        }

        var image = variants
            .SelectMany(v => v.Images ?? [])
            .OrderByDescending(i => i.IsMain == true)
            .ThenBy(i => i.Order ?? 0)
            .Select(i => i.ImageId.TrimToNull())
            .FirstOrDefault(id => id is not null);

        var price = active
            .SelectMany(v => v.Prices ?? [])
            .Select(p => p.DiscountPrice ?? p.SellPrice)
            .FirstOrDefault(p => p is not null);

        return new IkasCatalogProduct(
            product.Id,
            product.Name.TrimToNull() ?? product.Id,
            image,
            price,
            IsActive: product.Deleted != true && active.Count > 0,
            types,
            product.ProductOptionSetId is { } setId ? prompts.GetValueOrDefault(setId) : null
        );
    }

    private static IkasTrackedOrder ToOrder(WireTrackedOrder order)
    {
        var address = order.ShippingAddress;
        var recipient =
            $"{address?.FirstName} {address?.LastName}".Trim().TrimToNull() ?? order.Customer?.FullName.TrimToNull();
        var package = (order.OrderPackages ?? [])
            .Where(p => p.TrackingInfo?.TrackingNumber.TrimToNull() is not null)
            .OrderBy(p => p.CreatedAt ?? double.MaxValue)
            .FirstOrDefault();

        return new IkasTrackedOrder(
            order.Id,
            order.OrderNumber.TrimToNull() ?? order.Id,
            Instant(order.OrderedAt) ?? DateTimeOffset.UnixEpoch,
            order.Status,
            order.OrderPackageStatus,
            Instant(order.CancelledAt),
            Instant(order.DeliveredAt),
            (int)Math.Max(1, order.CustomerOrderCount ?? 1),
            recipient ?? string.Empty,
            address?.Phone.TrimToNull() ?? order.Customer?.Phone.TrimToNull() ?? string.Empty,
            address?.City?.Name.TrimToNull() ?? string.Empty,
            address?.District?.Name.TrimToNull() ?? string.Empty,
            string.Join(
                ' ',
                new[] { address?.AddressLine1, address?.AddressLine2 }.Select(l => l.TrimToNull()).OfType<string>()
            ),
            order.PaymentMethods?.Select(p => p.Type.TrimToNull()).FirstOrDefault(t => t is not null),
            (order.ShippingLines ?? []).Sum(s => s.FinalPrice ?? 0m),
            order.TotalFinalPrice ?? 0m,
            order.GiftPackageNote.TrimToNull(),
            order.Note.TrimToNull(),
            package?.TrackingInfo?.CargoCompany.TrimToNull(),
            package?.TrackingInfo?.TrackingNumber.TrimToNull(),
            package?.TrackingInfo?.TrackingLink.TrimToNull(),
            Instant(package?.CreatedAt),
            [.. (order.OrderLineItems ?? []).Select(ToLine)]
        );
    }

    private static IkasTrackedLine ToLine(WireTrackedLine line) =>
        new(
            line.Id,
            line.Status.TrimToNull(),
            line.Variant?.ProductId.TrimToNull(),
            line.Variant?.Name.TrimToNull() ?? string.Empty,
            line.Variant?.MainImageId.TrimToNull(),
            (int)Math.Max(1, Math.Round(line.Quantity ?? 1m)),
            line.FinalUnitPrice ?? line.DiscountPrice ?? line.Price ?? 0m,
            [
                .. (line.Variant?.VariantValues ?? [])
                    .Where(v =>
                        v.VariantTypeName.TrimToNull() is not null && v.VariantValueName.TrimToNull() is not null
                    )
                    .Select(v => new IkasVariantValue(v.VariantTypeName!.Trim(), v.VariantValueName!.Trim())),
            ],
            [
                .. (line.Options ?? [])
                    .Where(o => o.Type == "TEXT")
                    .Select(o => new IkasTextOption(
                        o.Name.TrimToNull() ?? string.Empty,
                        string.Join(' ', (o.Values ?? []).Select(v => v.Value.TrimToNull()).OfType<string>())
                    ))
                    .Where(o => o.Value.Length > 0),
            ]
        );

    private static DateTimeOffset? Instant(double? epochMilliseconds) =>
        epochMilliseconds is { } ms ? DateTimeOffset.FromUnixTimeMilliseconds((long)ms) : null;
}
