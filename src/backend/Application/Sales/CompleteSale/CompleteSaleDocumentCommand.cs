using KuyumSmart.Application.Common.Extensions;
using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Application.CurrentAccounts.Common;
using KuyumSmart.Application.Products.Common;
using KuyumSmart.Application.Sales.Common;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Banking;
using KuyumSmart.Domain.CurrentAccounts;
using KuyumSmart.Domain.Customers;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Sales.CompleteSale;

/// <summary>
/// Closes a fiş: what the customer took, what they handed over, and what is left between them.
/// </summary>
/// <param name="VaultId">The drawer everything physical moves through.</param>
/// <param name="CustomerId">Required whenever the document does not settle in full.</param>
/// <param name="OccurredAt">
/// When the deal was struck. Defaults to now — a jeweler entering last night's sale in the morning
/// needs it dated last night, or the day's takings are wrong for the rest of their life.
/// </param>
/// <remarks>
/// <para><b>One command, not three.</b> Sale, purchase and karma fiş are one conversation at the
/// counter, and the residual — <c>items − tenders</c> — is the only thing that tells them apart.
/// Three handlers would compute it three times and eventually disagree.</para>
///
/// <para><b>No draft.</b> The basket lives on the seller's phone until they hit "fişi tamamla". A
/// half-written document on the server would be a drawer movement nobody can explain if the tab
/// closes.</para>
/// </remarks>
public sealed record CompleteSaleDocumentCommand(
    int VaultId,
    int? CustomerId,
    DisplayCurrency Currency,
    /// <summary>
    /// The register any residual is carried in. Null means <paramref name="Currency"/> — the debt
    /// stays money.
    /// </summary>
    /// <remarks>
    /// A metal unit converts the residual to grams of fine metal at the day's rate, which is how a
    /// gold sale is ordinarily carried on account: "kalan 20 gram olsun". The choice is the seller's
    /// and cannot be inferred — carrying a debt in lira and carrying it in grams put the price risk
    /// on opposite sides of the counter.
    /// </remarks>
    SettlementUnit? CurrentAccountUnit,
    DateTimeOffset? OccurredAt,
    string? Notes,
    IReadOnlyList<SaleItemInput> Items,
    IReadOnlyList<SaleTenderInput> Tenders
) : ICommand<int>, ITenantScoped, ICacheInvalidating
{
    // The sale reports read off Products.Sold*, which step 4 below writes. Nothing caches the
    // documents themselves — a fiş list is a live thing a seller refreshes while working.
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags =>
        [CacheTags.SalesReport, CacheTags.TenantReport];
}

internal sealed class CompleteSaleDocumentCommandHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    IValuationService valuation,
    IGoldCoinCatalog coinCatalog,
    IExchangeRateService exchangeRates,
    TimeProvider timeProvider,
    ILogger<CompleteSaleDocumentCommandHandler> logger
) : ICommandHandler<CompleteSaleDocumentCommand, int>
{
    public async Task<Result<int>> Handle(CompleteSaleDocumentCommand request, CancellationToken cancellationToken)
    {
        if (request.Items.Count == 0 && request.Tenders.Count == 0)
            return Result.Failure<int>(SaleErrors.Empty);

        var vaultResult = await VaultAccess.FindWritableAsync(context, currentUser, request.VaultId, cancellationToken);
        if (vaultResult.IsFailure)
            return Result.Failure<int>(vaultResult.Error);

        var storeId = vaultResult.Value.StoreId;

        var written = await context.ExecuteInTransactionAsync(ct => WriteAsync(request, storeId, ct), cancellationToken);
        if (written.IsFailure)
            return Result.Failure<int>(written.Error);

        // Out here, not beside the `MarkSold` calls: `ExecuteInTransactionAsync` retries its action,
        // and a counter incremented inside would report one sale twice the moment a deadlock is
        // retried. A committed document is the only thing that means a piece actually left the shelf.
        foreach (var product in written.Value.SoldProducts)
            ProductSoldRecorder.Record(logger, product, currentUser.TenantId!.Value);

        return Result.Success(written.Value.DocumentId);
    }

    /// <summary>
    /// What the transaction produced: the fiş, and the pieces it took off the shelf.
    /// </summary>
    /// <remarks>
    /// The products come back out because reporting them has to happen after the commit — see
    /// <see cref="Handle"/>. Every entry is a product line on the document: <c>LoadProductsAsync</c>
    /// loads exactly the lines carrying a <c>ProductId</c>, and each of those is marked sold below.
    /// </remarks>
    private sealed record SaleWriteResult(int DocumentId, IReadOnlyCollection<Product> SoldProducts);

    /// <summary>
    /// Loads what the document touches, builds it, and writes everything it moves — all inside one
    /// transaction.
    /// </summary>
    /// <remarks>
    /// <para><b>Everything is loaded in here, not before.</b> <c>ExecuteInTransactionAsync</c> clears
    /// the change tracker before each attempt, so an entity read outside is detached by the time this
    /// runs: mutating it — a current-account balance, a product's <c>Sold*</c> fields — then writes
    /// nothing at all, silently, while the rows this method <i>adds</i> save normally. That is a
    /// ledger entry with no balance behind it, which is the one thing the module promises cannot
    /// happen.</para>
    ///
    /// <para>The order matters too. The document is saved first because its id is what every movement
    /// and ledger entry points back at.</para>
    /// </remarks>
    private async Task<Result<SaleWriteResult>> WriteAsync(
        CompleteSaleDocumentCommand request,
        int storeId,
        CancellationToken cancellationToken
    )
    {
        var productsResult = await LoadProductsAsync(request, storeId, cancellationToken);
        if (productsResult.IsFailure)
            return Result.Failure<SaleWriteResult>(productsResult.Error);

        var coinsResult = await LoadCoinsAsync(request, cancellationToken);
        if (coinsResult.IsFailure)
            return Result.Failure<SaleWriteResult>(coinsResult.Error);

        var bankAccounts = await ValidateBankAccountsAsync(request, cancellationToken);
        if (bankAccounts.IsFailure)
            return Result.Failure<SaleWriteResult>(bankAccounts.Error);

        var occurredAt = request.OccurredAt ?? timeProvider.GetUtcNow();
        var coins = coinsResult.Value;
        var products = productsResult.Value;

        var itemsResult = BuildItems(request, products, coins);
        if (itemsResult.IsFailure)
            return Result.Failure<SaleWriteResult>(itemsResult.Error);

        var tendersResult = await BuildTendersAsync(request, coins, cancellationToken);
        if (tendersResult.IsFailure)
            return Result.Failure<SaleWriteResult>(tendersResult.Error);

        var items = itemsResult.Value;
        var tenders = tendersResult.Value;

        var totals = new SaleTotals(
            ItemsTotal: items.Sum(i => i.LineTotal),
            TendersTotal: tenders.Sum(t => t.LineAmount),
            PureGoldOut: items.Sum(i => i.PureGoldGrams),
            PureGoldIn: tenders.Sum(t => t.PureGoldGrams)
        );

        if (!totals.IsSettled && request.CustomerId is null)
            return Result.Failure<SaleWriteResult>(SaleErrors.CustomerRequiredForCredit);

        var accountResult = await FindAccountAsync(request.CustomerId, totals, cancellationToken);
        if (accountResult.IsFailure)
            return Result.Failure<SaleWriteResult>(accountResult.Error);

        var account = accountResult.Value;

        var residualResult = await ResolveResidualAsync(request, totals, cancellationToken);
        if (residualResult.IsFailure)
            return Result.Failure<SaleWriteResult>(residualResult.Error);

        var residual = residualResult.Value;

        var tenantId = currentUser.TenantId!.Value;
        var documentNo = await SaleDocumentNumbering.NextAsync(context, tenantId, occurredAt.Year, cancellationToken);

        var counterContext = new SaleDocumentContext(occurredAt, currentUser.UserId, currentUser.FullName);

        var document = SaleDocument.Complete(
            documentNo,
            storeId,
            request.VaultId,
            request.CustomerId,
            request.Currency,
            totals,
            residual,
            counterContext,
            request.Notes?.Trim()
        );

        foreach (var item in items)
            document.Items.Add(item);

        foreach (var tender in tenders)
            document.Tenders.Add(tender);

        context.SaleDocuments.Add(document);
        await context.SaveChangesAsync(cancellationToken);

        var movementContext = new VaultMovementContext(
            occurredAt,
            currentUser.UserId,
            currentUser.FullName,
            VaultSourceKind.SaleDocument,
            document.Id,
            Currency: request.Currency.ToSettlementUnit()
        );

        // The drawer's balances, tracked and in one query, so VaultPosting's Local lookup hits for
        // every line below. Left out, each distinct valuable on the fiş costs its own round trip while
        // the transaction holds locks the next seller is waiting on — a ten-line fiş, ten of them.
        await context.VaultBalances.Where(b => b.VaultId == request.VaultId).LoadAsync(cancellationToken);

        // ── What left the drawer ──────────────────────────────────────────────
        foreach (var item in items)
        {
            if (item.Asset is not { } asset)
            {
                MarkSold(products[item.ProductId!.Value], item, document, occurredAt);
                continue;
            }

            var movement = VaultMovement.Create(
                request.VaultId,
                asset,
                item.Quantity,
                VaultMovementType.SaleItemOut,
                movementContext with { UnitPrice = item.UnitPrice, Amount = item.LineTotal }
            );

            var posted = await VaultPosting.ApplyAsync(context, movement, cancellationToken);
            if (posted.IsFailure)
                return Result.Failure<SaleWriteResult>(posted.Error);
        }

        // ── What arrived ──────────────────────────────────────────────────────
        foreach (var tender in tenders.Where(t => t.TenderKind.MovesTheDrawer()))
        {
            var movement = VaultMovement.Create(
                request.VaultId,
                tender.Asset,
                tender.Quantity,
                VaultMovementType.SaleTender,
                movementContext with { UnitPrice = tender.UnitPrice, Amount = tender.LineAmount }
            );

            var posted = await VaultPosting.ApplyAsync(context, movement, cancellationToken);
            if (posted.IsFailure)
                return Result.Failure<SaleWriteResult>(posted.Error);
        }

        // ── What is left between the two of them ──────────────────────────────
        if (account is not null && !totals.IsSettled)
            await PostResidual(account, document, totals, residual, occurredAt, cancellationToken);

        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Two sellers moved this drawer at once and this one lost the race. Retry, do not merge —
            // the quantities this handler read are stale, and merging would invent metal.
            return Result.Failure<SaleWriteResult>(VaultErrors.BalanceChanged);
        }

        return Result.Success(new SaleWriteResult(document.Id, products.Values));
    }

    /// <summary>
    /// Keeps <c>Product.Sold*</c> in step with the document.
    /// </summary>
    /// <remarks>
    /// <b>Deliberate duplication.</b> Every sales report, the pulse panel and the sales calendar read
    /// <c>Products WHERE SoldAt IS NOT NULL</c> off a covering index. Writing both here is what lets
    /// all of them keep working unchanged; moving reporting onto <c>SaleDocument</c> is its own job,
    /// and doing it halfway would leave two half-right answers.
    /// </remarks>
    private static void MarkSold(Product product, SaleDocumentItem item, SaleDocument document, DateTimeOffset occurredAt) =>
        product.MarkSold(item.LineTotal, document.Currency, occurredAt, document.SellerId, document.SellerFullName);

    /// <summary>
    /// Works out which register the residual is carried in, converting it to fine grams when the
    /// seller asked for metal.
    /// </summary>
    /// <remarks>
    /// <para><b>The rate is fetched here, never accepted from the client.</b> A client-supplied gram
    /// rate is a record of what the shop was told it was quoted, and this one decides how much metal
    /// a customer owes for years afterwards.</para>
    ///
    /// <para>Unlike a line price, a missing rate is <b>fatal</b> here rather than swallowed. A line
    /// with no quote falls back to a price the seller types; there is nothing to type here, and
    /// guessing would invent a debt in the wrong size.</para>
    /// </remarks>
    private async Task<Result<LedgerResidual>> ResolveResidualAsync(
        CompleteSaleDocumentCommand request,
        SaleTotals totals,
        CancellationToken cancellationToken
    )
    {
        var money = request.Currency.ToSettlementUnit();
        var unit = request.CurrentAccountUnit ?? money;

        // A settled fiş carries nothing, so the register is a decision about nothing. Recorded as the
        // document's own money so a statement never reads a gram debt of zero.
        if (totals.IsSettled)
            return Result.Success(LedgerResidual.InMoney(money, 0m));

        if (!unit.IsMetal())
        {
            // Another currency would need a second conversion and a second rate, and the document's
            // own totals would no longer explain the entry. Refused rather than converted.
            return unit == money
                ? Result.Success(LedgerResidual.InMoney(money, totals.CurrentAccountAmount))
                : Result.Failure<LedgerResidual>(SaleErrors.ResidualCurrencyMismatch);
        }

        // The same call the POS screen previews the conversion with — see
        // IExchangeRateService.GetMetalGramRateAsync. One door, so the grams the seller says out loud
        // and the grams written here cannot come off two different instruments.
        var gramRate = (await exchangeRates.GetMetalGramRateAsync(unit, request.Currency, cancellationToken))?.Price;

        if (gramRate is not > 0m)
        {
            return Result.Failure<LedgerResidual>(
                unit == SettlementUnit.PureSilverGram
                    ? ExchangeRateErrors.SilverRateUnavailable
                    : ExchangeRateErrors.GoldRateUnavailable
            );
        }

        return Result.Success(LedgerResidual.InMetal(unit, totals.CurrentAccountAmount, gramRate.Value));
    }

    /// <summary>Posts what the document did not settle onto the customer's current account.</summary>
    /// <remarks>
    /// Posted in <paramref name="residual"/>'s register, which may be grams rather than money — see
    /// <see cref="LedgerResidual"/>. The entry type still comes from the <i>money</i> residual's sign:
    /// converting to grams cannot change who owes whom, and reading the sign off the converted figure
    /// would make that depend on a rate.
    /// </remarks>
    private async Task PostResidual(
        CurrentAccount account,
        SaleDocument document,
        SaleTotals totals,
        LedgerResidual residual,
        DateTimeOffset occurredAt,
        CancellationToken cancellationToken
    )
    {
        var unit = residual.Unit;

        // Positive residual: the customer owes, which is a Sale entry. Negative: the shop owes for
        // metal it took in, which is a Purchase. Both factories take a positive magnitude — the sign
        // is the entry type's, never the caller's.
        var entryType =
            totals.CurrentAccountAmount > 0 ? CurrentAccountEntryType.Sale : CurrentAccountEntryType.Purchase;

        var entry = CurrentAccountEntry.Create(
            account.Id,
            unit,
            Math.Abs(residual.Amount),
            entryType,
            new CurrentAccountEntryContext(
                occurredAt,
                currentUser.UserId,
                currentUser.FullName,
                CurrentAccountSourceKind.SaleDocument,
                document.Id,
                document.VaultId,
                document.DocumentNo
            )
        );

        await LedgerPosting.ApplyAsync(context, entry, cancellationToken);
    }

    // ── Loading ───────────────────────────────────────────────────────────────

    private async Task<Result<Dictionary<int, Product>>> LoadProductsAsync(
        CompleteSaleDocumentCommand request,
        int storeId,
        CancellationToken cancellationToken
    )
    {
        var ids = request.Items.Where(i => i.ProductId is not null).Select(i => i.ProductId!.Value).ToList();

        if (ids.Count == 0)
            return Result.Success(new Dictionary<int, Product>());

        var products = await context.Products.Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, cancellationToken);

        foreach (var id in ids)
        {
            if (!products.TryGetValue(id, out var product))
                return Result.Failure<Dictionary<int, Product>>(SaleErrors.ProductNotFound(id));

            // A Product row is one physical piece, so a second line is the same ring sold twice — it
            // would take the price twice and mark the product sold once.
            if (ids.Count(other => other == id) > 1)
                return Result.Failure<Dictionary<int, Product>>(SaleErrors.ProductListedTwice(product.Code));

            if (product.State != ProductState.Active)
                return Result.Failure<Dictionary<int, Product>>(SaleErrors.ProductNotSellable(product.Code));

            // The tenant filter does not narrow to a store, so a seller could otherwise sell stock
            // from a branch they have never set foot in.
            if (product.StoreId != storeId)
                return Result.Failure<Dictionary<int, Product>>(SaleErrors.ProductNotInStore(product.Code));
        }

        return Result.Success(products);
    }

    /// <summary>
    /// The catalog, plus the check that every coin this fiş names is in it.
    /// </summary>
    /// <remarks>
    /// A coin id that names nothing would put a line on the fiş and a row in the drawer that no count
    /// sheet and no valuation can ever resolve.
    /// </remarks>
    private async Task<Result<IReadOnlyDictionary<int, GoldCoin>>> LoadCoinsAsync(
        CompleteSaleDocumentCommand request,
        CancellationToken cancellationToken
    )
    {
        var ids = request
            .Items.Select(i => i.GoldCoinId)
            .Concat(request.Tenders.Select(t => t.GoldCoinId))
            .OfType<int>()
            .Distinct();

        var known = await coinCatalog.EnsureKnownAsync(ids, cancellationToken);

        return known.IsFailure
            ? Result.Failure<IReadOnlyDictionary<int, GoldCoin>>(known.Error)
            : Result.Success(await coinCatalog.AllAsync(cancellationToken));
    }

    /// <summary>
    /// Refuses the fiş when a card or transfer tender names an account that is gone or closed.
    /// </summary>
    /// <remarks>
    /// Validates rather than loads: nothing downstream needs the rows, only the verdict. Projected to
    /// the two fields the verdict is made of, so a fiş does not drag whole account entities — IBAN and
    /// all — through the change tracker to answer a yes/no.
    /// </remarks>
    private async Task<Result> ValidateBankAccountsAsync(
        CompleteSaleDocumentCommand request,
        CancellationToken cancellationToken
    )
    {
        var ids = request.Tenders.Select(t => t.BankAccountId).OfType<int>().Distinct().ToList();

        if (ids.Count == 0)
            return Result.Success();

        var accounts = await context
            .BankAccounts.AsNoTracking()
            .Where(a => ids.Contains(a.Id))
            .Select(a => new { a.Id, a.Name, a.IsActive })
            .ToDictionaryAsync(a => a.Id, cancellationToken);

        foreach (var id in ids)
        {
            if (!accounts.TryGetValue(id, out var account))
                return Result.Failure(SaleErrors.BankAccountNotFound(id));

            if (!account.IsActive)
                return Result.Failure(SaleErrors.BankAccountInactive(account.Name));
        }

        return Result.Success();
    }

    // ── Building ──────────────────────────────────────────────────────────────

    private static Result<List<SaleDocumentItem>> BuildItems(
        CompleteSaleDocumentCommand request,
        Dictionary<int, Product> products,
        IReadOnlyDictionary<int, GoldCoin> coins
    )
    {
        var items = new List<SaleDocumentItem>(request.Items.Count);

        foreach (var input in request.Items)
        {
            if (input.ProductId is { } productId)
            {
                var product = products[productId];

                // Physics, from the product's own metal, karat and net weight — never from the
                // client, and never from the karat alone: a silver mark converts just as happily and
                // would book the bracelet's 46 g into the shop's gold position. PureMetal answers it
                // for a product exactly as it does for a drawer line.
                items.Add(SaleDocumentItem.ForProduct(product, input.UnitPrice, PureMetal.GoldOf(product)));
                continue;
            }

            if (input.Asset is not { } asset || !asset.IsValid())
                return Result.Failure<List<SaleDocumentItem>>(ValuableErrors.InvalidReference(input.Asset?.AssetKey ?? "?"));

            items.Add(
                SaleDocumentItem.ForValuable(
                    asset,
                    input.Quantity,
                    input.UnitPrice,
                    PureMetal.GoldOf(asset, input.Quantity, coins),
                    input.Description?.Trim()
                )
            );
        }

        return Result.Success(items);
    }

    private async Task<Result<List<SaleDocumentTender>>> BuildTendersAsync(
        CompleteSaleDocumentCommand request,
        IReadOnlyDictionary<int, GoldCoin> coins,
        CancellationToken cancellationToken
    )
    {
        var tenders = new List<SaleDocumentTender>(request.Tenders.Count);

        foreach (var input in request.Tenders)
        {
            var asset = input.Asset;

            if (!asset.IsValid())
                return Result.Failure<List<SaleDocumentTender>>(ValuableErrors.InvalidReference(asset.AssetKey));

            tenders.Add(
                SaleDocumentTender.Take(
                    input.TenderKind,
                    asset,
                    input.Quantity,
                    input.UnitPrice,
                    PureMetal.GoldOf(asset, input.Quantity, coins),
                    await MarketRateAsync(asset, input.Quantity, request.Currency, cancellationToken),
                    input.CardTerms,
                    input.BankAccountId,
                    input.Description?.Trim()
                )
            );
        }

        return Result.Success(tenders);
    }

    /// <summary>
    /// The market rate behind the line, recorded beside the price the seller actually agreed.
    /// </summary>
    /// <remarks>
    /// Asked here rather than accepted from the client: a client-supplied rate is a record of what the
    /// shop was told it was quoted. A failure is swallowed to <c>null</c> — the price was negotiated
    /// and the fiş is valid without a rate, so a rate feed being down must not stop a sale.
    /// </remarks>
    private async Task<decimal?> MarketRateAsync(
        ValuableRef asset,
        decimal quantity,
        DisplayCurrency currency,
        CancellationToken cancellationToken
    )
    {
        var result = await valuation.ValueAsync(asset, quantity, ValuationSide.Buy, currency, cancellationToken);

        return result.IsSuccess ? result.Value.RateUsed : null;
    }

    private async Task<Result<CurrentAccount?>> FindAccountAsync(
        int? customerId,
        SaleTotals totals,
        CancellationToken cancellationToken
    )
    {
        if (customerId is not { } id)
            return Result.Success<CurrentAccount?>(null);

        var account = await context
            .CurrentAccounts.Include(a => a.Balances)
            .FirstOrDefaultAsync(a => a.CustomerId == id, cancellationToken);

        if (account is null)
            return Result.Failure<CurrentAccount?>(CustomerErrors.NotFound(id));

        // A closed account only blocks the fiş when the fiş would post to it. A paid-up sale to a
        // customer whose account was closed is an ordinary sale.
        if (!account.IsActive && !totals.IsSettled)
            return Result.Failure<CurrentAccount?>(CurrentAccountErrors.Inactive);

        return Result.Success<CurrentAccount?>(account);
    }
}
