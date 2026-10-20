using KuyumSmart.Application.Common.Interfaces.Marketplace;
using KuyumSmart.Application.Marketplace.Ikas.Common;
using KuyumSmart.Domain.Marketplace;

namespace KuyumSmart.Infrastructure.Services.Marketplace.Ikas;

/// <summary>
/// The shop's ikas store, read live — what <see cref="IIkasClient"/> promises, put together from the wire
/// (<see cref="IkasAdminApi"/>: the token, GraphQL, the call budget), a search's reading (<see cref="IkasSearchReader"/>)
/// and an invoice's file (<see cref="IkasInvoiceFiles"/>).
/// </summary>
internal sealed class IkasClient(IkasAdminApi api, IkasSearchReader searches, IkasInvoiceFiles invoices) : IIkasClient
{
    public async Task<Result> VerifyCredentialsAsync(
        string clientId,
        string clientSecret,
        CancellationToken cancellationToken
    )
    {
        string token;
        try
        {
            token = await api.RequestTokenAsync(clientId, clientSecret, cancellationToken);
        }
        catch (IkasFaultException fault)
        {
            return Result.Failure(
                fault.Error == MarketplaceErrors.CredentialsRejected
                    ? MarketplaceErrors.InvalidCredentials
                    : fault.Error
            );
        }

        // A token proves the credentials; one order proves the app may read orders. That read refused — not throttled,
        // not unreachable — is the app's access, which only the owner can grant, in the ikas admin panel.
        var (result, authRejected) = await api.PostAsync<ListOrderData>(
            clientId,
            token,
            IkasGraphQlDocuments.ListOrders,
            IkasVariables.List(period: null, packageStatus: null, search: null, page: 1, pageSize: 1),
            "verify",
            cancellationToken
        );

        if (authRejected)
            return Result.Failure(MarketplaceErrors.InvalidCredentials);
        if (result.IsSuccess)
            return Result.Success();
        return Result.Failure(
            result.Error == MarketplaceErrors.RequestRejected ? MarketplaceErrors.OrdersNotReadable : result.Error
        );
    }

    public async Task<Result<IkasOrderList>> ListOrdersAsync(
        IkasCredentials credentials,
        IkasOrderSearch search,
        CancellationToken cancellationToken
    )
    {
        var text = IkasSearchText.Parse(search.Search);

        // Typed, but nothing in it to look for ("#", "##"): a search that finds nothing — not, with no days asked, every
        // order the shop has.
        if (text is null && !string.IsNullOrWhiteSpace(search.Search))
            return new IkasOrderList([], 0, search.Page, search.PageSize, searchScanLimit: null);

        // A search is ranked — the order whose number was typed first — so every match is read, and the page and the
        // total are taken from them here. Without one, ikas pages the list itself.
        if (text is not null)
        {
            var read = await searches.RankedRowsAsync(
                new IkasSearchScope(credentials, search.Period, search.PackageStatus),
                text,
                fresh: search.Page == 1,
                cancellationToken
            );
            if (read.IsFailure)
                return Result.Failure<IkasOrderList>(read.Error);

            var rows = read.Value.Rows;
            return new IkasOrderList(
                [.. rows.Skip((search.Page - 1) * search.PageSize).Take(search.PageSize)],
                rows.Count,
                search.Page,
                search.PageSize,
                read.Value.ScanLimit
            );
        }

        var result = await api.QueryAsync<ListOrderData>(
            credentials,
            IkasGraphQlDocuments.ListOrders,
            IkasVariables.List(search.Period, search.PackageStatus, search: null, search.Page, search.PageSize),
            "listOrders",
            cancellationToken
        );
        if (result.IsFailure)
            return Result.Failure<IkasOrderList>(result.Error);

        var page = result.Value.ListOrder;
        return new IkasOrderList(
            [.. (page?.Data ?? []).Select(IkasOrderMapper.ToListItem)],
            page?.Count ?? 0,
            search.Page,
            search.PageSize,
            searchScanLimit: null
        );
    }

    public Task<Result<IReadOnlyList<IkasOrderChange>>> ListPaidOrdersChangedSinceAsync(
        IkasCredentials credentials,
        DateTimeOffset since,
        CancellationToken cancellationToken
    ) =>
        ReadChangedSinceAsync(
            credentials,
            since,
            IkasGraphQlDocuments.ListPaidOrdersChangedSince,
            IkasVariables.PaidChangedSince,
            "listPaidOrdersChangedSince",
            IkasOrderMapper.ToChange,
            cancellationToken
        );

    public Task<Result<IReadOnlyList<IkasOrderClosureSnapshot>>> ListOrdersChangedSinceAsync(
        IkasCredentials credentials,
        DateTimeOffset since,
        CancellationToken cancellationToken
    ) =>
        ReadChangedSinceAsync(
            credentials,
            since,
            IkasGraphQlDocuments.ListOrdersChangedSince,
            IkasVariables.ChangedSince,
            "listOrdersChangedSince",
            IkasOrderMapper.ToClosureSnapshot,
            cancellationToken
        );

    /// <summary>
    /// Every order of a "changed since" read, each once and as last read — a failure on any call fails the whole read.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Read by key, never by page number. Paged by number, a list that changes between two pages shifts under the read:
    /// an order that leaves it (a refund takes one out of the paid list) moves every order behind it up by one, and the
    /// first of the next page slips onto the page already read. That order changed before the read began, so the
    /// caller's checkpoint moves past it and it is lost for good — for the invoicing run, never invoiced by itself.
    /// </para>
    /// <para>
    /// So the list is read the earliest change first, and each call asks from where the last one ended: changed at or
    /// after the last <c>updatedAt</c> read, always the first page. At or after, because several orders can share a
    /// millisecond and the page may have ended among them; the ones of that millisecond already read are left out by id,
    /// so none comes twice and the next page always brings something new. An order leaving the list or moving cannot
    /// carry an unread one behind the cursor; one changed during the read moves to the end and is read there again — kept
    /// as read last. Only a short page ends the read.
    /// </para>
    /// <para>
    /// More orders in one millisecond than a page holds (a bulk change in ikas) need nothing else: the cursor stays and
    /// the ids left out grow a page a time until that millisecond is read. A full page that brings nothing new — ikas
    /// ignoring the ids left out — or that gives no <c>updatedAt</c> to go on from fails the read rather than asking
    /// forever: the caller keeps its checkpoint and asks again next turn.
    /// </para>
    /// </remarks>
    private async Task<Result<IReadOnlyList<TRow>>> ReadChangedSinceAsync<TRow>(
        IkasCredentials credentials,
        DateTimeOffset since,
        string document,
        Func<long, IReadOnlyCollection<string>, object> variables,
        string operation,
        Func<WireOrder, TRow> map,
        CancellationToken cancellationToken
    )
    {
        var orders = new Dictionary<string, WireOrder>(StringComparer.Ordinal);
        var from = since.ToUnixTimeMilliseconds();
        var readAtFrom = new HashSet<string>(StringComparer.Ordinal);
        while (true)
        {
            var result = await api.QueryAsync<ListOrderData>(
                credentials,
                document,
                variables(from, [.. readAtFrom]),
                operation,
                cancellationToken
            );
            if (result.IsFailure)
                return Result.Failure<IReadOnlyList<TRow>>(result.Error);

            var page = result.Value.ListOrder?.Data ?? [];
            foreach (var order in page)
                orders[order.Id] = order;
            if (page.Count < IkasVariables.PageLimit)
                break;

            if (Millisecond(page[^1]) is not { } last || last < from)
                return Result.Failure<IReadOnlyList<TRow>>(MarketplaceErrors.RequestRejected);
            if (last > from)
            {
                from = last;
                readAtFrom.Clear();
            }

            var known = readAtFrom.Count;
            readAtFrom.UnionWith(page.Where(o => Millisecond(o) == from).Select(o => o.Id));
            if (readAtFrom.Count == known)
                return Result.Failure<IReadOnlyList<TRow>>(MarketplaceErrors.RequestRejected);
        }

        return orders.Values.Select(map).ToList();
    }

    /// <summary>When the order last changed, to the millisecond ikas keeps it at — the read's key.</summary>
    private static long? Millisecond(WireOrder order) =>
        IkasOrderMapper.Instant(order.UpdatedAt)?.ToUnixTimeMilliseconds();

    public async Task<Result<IkasOrderCountsDto>> CountOrdersAsync(
        IkasCredentials credentials,
        IkasOrderCountSearch search,
        CancellationToken cancellationToken
    )
    {
        var text = IkasSearchText.Parse(search.Search);

        // Several words cannot be counted by ikas. One reading across every period, then each period counted here — the
        // same matches the list would page through. A period older than where a cut-off reading stopped is a floor.
        if (text is { NeedsLocalMatch: true })
        {
            var across = new IkasOrderPeriod(search.Periods.Min(p => p.From), search.Periods.Max(p => p.To));
            var matches = await searches.MatchingOrdersAsync(
                new IkasSearchScope(credentials, across, search.PackageStatus),
                text,
                cancellationToken
            );
            if (matches.IsFailure)
                return Result.Failure<IkasOrderCountsDto>(matches.Error);

            var (orders, scanLimit, readBackTo) = matches.Value;
            var placed = orders.Select(o => IkasOrderMapper.Instant(o.OrderedAt)).ToList();
            return new IkasOrderCountsDto([
                .. search.Periods.Select(p => new IkasPeriodCountDto(
                    placed.Count(at => at >= p.From && at < p.To),
                    AtLeast: scanLimit is not null && !(p.From > readBackTo)
                )),
            ]);
        }

        // One word or none: ikas counts every period in one call. A search's list reads at most ScanCap matches, so a
        // period past it shows what its list holds — the cap — and says it holds more.
        var variables = new Dictionary<string, object?>
        {
            ["orderPackageStatus"] = IkasVariables.PackageStatus(search.PackageStatus),
            ["search"] = text?.Words[0],
        };
        for (var i = 0; i < search.Periods.Count; i++)
            variables[$"p{i}"] = IkasVariables.OrderedAt(search.Periods[i]);

        var counts = await api.ReadCountsAsync(
            credentials,
            IkasGraphQlDocuments.CountOrders(search.Periods.Count),
            variables,
            "p",
            search.Periods.Count,
            "countOrders",
            cancellationToken
        );
        if (counts.IsFailure)
            return Result.Failure<IkasOrderCountsDto>(counts.Error);

        return new IkasOrderCountsDto([
            .. counts.Value.Select(count =>
                text is not null && count > IkasSearchReader.ScanCap
                    ? new IkasPeriodCountDto(IkasSearchReader.ScanCap, AtLeast: true)
                    : new IkasPeriodCountDto(count, AtLeast: false)
            ),
        ]);
    }

    public async Task<Result<IkasOrderDetailDto>> GetOrderAsync(
        IkasCredentials credentials,
        string orderId,
        CancellationToken cancellationToken
    )
    {
        var result = await api.QueryAsync<ListOrderData>(
            credentials,
            IkasGraphQlDocuments.GetOrder,
            new { id = orderId },
            "getOrder",
            cancellationToken
        );
        if (result.IsFailure)
            return Result.Failure<IkasOrderDetailDto>(result.Error);

        return OrderIn(result.Value, orderId) is { } order
            ? IkasOrderMapper.ToDetail(order)
            : Result.Failure<IkasOrderDetailDto>(MarketplaceErrors.OrderNotFound);
    }

    public async Task<Result<IkasInvoiceFile>> DownloadInvoiceAsync(
        IkasCredentials credentials,
        string orderId,
        string invoiceId,
        CancellationToken cancellationToken
    )
    {
        // The order's invoices first: they prove the invoice is this order's, and name the file.
        var read = await api.QueryAsync<ListOrderData>(
            credentials,
            IkasGraphQlDocuments.Invoices,
            new { id = orderId },
            "orderInvoices",
            cancellationToken
        );
        if (read.IsFailure)
            return Result.Failure<IkasInvoiceFile>(read.Error);

        if (OrderIn(read.Value, orderId) is not { } order)
            return Result.Failure<IkasInvoiceFile>(MarketplaceErrors.OrderNotFound);

        var invoice = order.Invoices?.FirstOrDefault(i => i.Id == invoiceId);
        if (invoice is null)
            return Result.Failure<IkasInvoiceFile>(MarketplaceErrors.InvoiceNotFound);

        var download = await api.QueryAsync<DownloadInvoiceData>(
            credentials,
            IkasGraphQlDocuments.DownloadInvoice,
            new { input = new { orderId, invoiceId } },
            "downloadInvoice",
            cancellationToken
        );
        if (download.IsFailure)
            return Result.Failure<IkasInvoiceFile>(download.Error);

        var answer = download.Value.DownloadOrderInvoice?.Trim();
        if (string.IsNullOrEmpty(answer))
            return Result.Failure<IkasInvoiceFile>(MarketplaceErrors.InvoiceFileUnavailable);

        return await invoices.ReadAsync(answer, cancellationToken) is { } content
            ? new IkasInvoiceFile(content, IkasInvoiceFiles.FileName(invoice.InvoiceNumber ?? invoice.Id))
            : Result.Failure<IkasInvoiceFile>(MarketplaceErrors.InvoiceFileUnavailable);
    }

    public async Task<Result<IkasInvoiceSource>> GetInvoiceSourceAsync(
        IkasCredentials credentials,
        string orderId,
        CancellationToken cancellationToken
    )
    {
        var result = await api.QueryAsync<ListOrderData>(
            credentials,
            IkasGraphQlDocuments.GetOrder,
            new { id = orderId },
            "getInvoiceSource",
            cancellationToken
        );
        if (result.IsFailure)
            return Result.Failure<IkasInvoiceSource>(result.Error);

        return OrderIn(result.Value, orderId) is { } order
            ? IkasOrderMapper.ToInvoiceSource(order)
            : Result.Failure<IkasInvoiceSource>(MarketplaceErrors.OrderNotFound);
    }

    public async Task<Result> AddOrderInvoiceAsync(
        IkasCredentials credentials,
        IkasOrderInvoiceRecord invoice,
        CancellationToken cancellationToken
    )
    {
        // The invoice is recorded as issued by the app these credentials belong to.
        var app = await api.QueryAsync<AuthorizedAppData>(
            credentials,
            IkasGraphQlDocuments.GetAuthorizedApp,
            new { },
            "getAuthorizedApp",
            cancellationToken
        );
        if (app.IsFailure)
            return Result.Failure(app.Error);
        if (app.Value.GetAuthorizedApp?.Id.TrimToNull() is not { } appId)
            return Result.Failure(MarketplaceErrors.RequestRejected);

        // ikas keeps the file itself, not a link to it; where PayFlex shows the invoice rides along in invoiceData. The
        // customer is not notified from ikas: PayFlex already delivered the invoice.
        var added = await api.QueryAsync<AddOrderInvoiceData>(
            credentials,
            IkasGraphQlDocuments.AddOrderInvoice,
            new
            {
                input = new
                {
                    appId,
                    orderId = invoice.OrderId,
                    invoiceNumber = invoice.InvoiceNumber,
                    type = invoice.IsCompany ? "COMPANY" : "INDIVIDUAL",
                    base64 = Convert.ToBase64String(invoice.Pdf),
                    sendNotificationToCustomer = false,
                    invoiceData = new
                    {
                        source = "KuyumSmart",
                        viewUrl = invoice.ViewUrl,
                        ettn = invoice.Ettn,
                    },
                },
            },
            "addOrderInvoice",
            cancellationToken
        );

        return added.IsFailure ? Result.Failure(added.Error) : Result.Success();
    }

    /// <summary>The order asked for by id — never another one ikas returned in its place.</summary>
    private static WireOrder? OrderIn(ListOrderData data, string orderId) =>
        data.ListOrder?.Data?.FirstOrDefault(o => o.Id == orderId);
}
