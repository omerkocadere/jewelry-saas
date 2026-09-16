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

/// <summary>A has gram rate somebody at the counter typed, for one currency.</summary>
/// <remarks>
/// <para>A list, because one fiş can carry more than one currency: a dollar tender inside a ₺ fiş
/// wants the dollar's own has rate, and that is a different number. All of it is ignored while the
/// feed can speak — this field is read in its silence and nowhere else.</para>
///
/// <para><b>Entered, and the name says so.</b> The screen sends this only when it has actually shown
/// somebody a field and somebody has filled it in; the feed's own figure never reaches the wire. A
/// contract that merely said "rate" is how a healthy screen came to post the feed's number back as a
/// declaration and have it sealed <c>Entered</c>.</para>
/// </remarks>
public sealed record EnteredPureGoldRate(DisplayCurrency Currency, decimal Rate);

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
    IReadOnlyList<SaleTenderInput> Tenders,
    /// <summary>
    /// The owner has been shown that a line trades at a loss and means it.
    /// </summary>
    /// <remarks>
    /// <para>Only an owner can set this to any effect — staff are refused outright and have nothing to
    /// confirm. It rides on the command rather than being inferred, because "the shop is knowingly
    /// selling under cost" is a decision somebody made, and a server that assumed it would be making
    /// that decision on their behalf every time a rate moved.</para>
    ///
    /// <para>False by default, so an older client, a script, or a retry cannot agree to it by
    /// omission.</para>
    /// </remarks>
    bool AcceptLoss = false,
    /// <summary>
    /// The rate or rates the counter typed while the feed was silent. Ignored whenever it can speak,
    /// and never carrying anything the feed said — see <see cref="EnteredPureGoldRate"/>.
    /// </summary>
    IReadOnlyList<EnteredPureGoldRate>? EnteredPureGoldRates = null
) : ICommand<int>, ITenantScoped, ICacheInvalidating
{
    // The sale reports read off Products.Sold*, which step 4 below writes. Nothing caches the
    // documents themselves — a fiş list is a live thing a seller refreshes while working.
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags =>
        [CacheTags.SalesReport, CacheTags.TenantReport, CacheTags.ProfitReport, CacheTags.VaultPosition];
}

internal sealed class CompleteSaleDocumentCommandHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    IValuationService valuation,
    IGoldCoinCatalog coinCatalog,
    IExchangeRateService exchangeRates,
    VaultPosting vaultPosting,
    PureGoldRates rates,
    TimeProvider timeProvider,
    ILogger<CompleteSaleDocumentCommandHandler> logger
) : ICommandHandler<CompleteSaleDocumentCommand, int>
{
    public async Task<Result<int>> Handle(CompleteSaleDocumentCommand request, CancellationToken cancellationToken)
    {
        if (request.Items.Count == 0 && request.Tenders.Count == 0)
            return Result.Failure<int>(SaleErrors.Empty);

        // The seal: one has gram rate for the whole fiş, asked once. Every profit figure on the
        // document and on each of its lines is computed against this number, so that the item side and
        // the tender side cannot be priced off two different instants and leave the document's own
        // arithmetic not adding up.
        //
        // What the counter typed is declared first, and PureGoldRates decides which figure actually
        // stands — it never reads these while the feed can speak. Declaring has to happen before the
        // first write to the drawer: VaultPosting reads the same PureGoldRates instance, so a figure
        // declared here reaches the drawer's movements on its own.
        //
        // OUTSIDE THE TRANSACTION, AND THAT IS THE POINT. This used to sit inside WriteAsync, which
        // ExecuteInTransactionAsync retries: the first attempt declared and then resolved, and the
        // second attempt declared again over a currency already settled for this unit of work.
        // PureGoldRates refuses that now, so left where it was, a deadlock retry — a transient fault
        // the customer never sees — would have thrown out of a sale that was about to succeed.
        // Declared once, before any attempt, a retry re-reads nothing and changes nothing.
        foreach (var entered in request.EnteredPureGoldRates ?? [])
            rates.Declare(entered.Currency, entered.Rate);

        var written = await context.ExecuteInTransactionAsync(WriteDrawerAsync, cancellationToken);
        if (written.IsFailure)
            return Result.Failure<int>(written.Error);

        // Out here, not beside the `MarkSold` calls: `ExecuteInTransactionAsync` retries its action,
        // and a counter incremented inside would report one sale twice the moment a deadlock is
        // retried. A committed document is the only thing that means a piece actually left the shelf.
        foreach (var product in written.Value.SoldProducts)
            ProductSoldRecorder.Record(logger, product, currentUser.TenantId!.Value);

        return Result.Success(written.Value.DocumentId);

        // Finds the drawer everything moves through, then writes the fiş through it.
        //
        // INSIDE THE TRANSACTION, AND THAT IS THE POINT. This read used to sit outside it, which cost
        // the fiş a whole extra round trip to the database: ExecuteInTransactionAsync clears the change
        // tracker before each attempt, so the drawer read out there was detached by the time
        // VaultPosting.VaultOfAsync looked for it in Local — and that lookup, whose own docblock says it
        // "issues no query at all" because every caller has already loaded its vault, quietly went to
        // the server for a row this handler had just read. One read now, tracked, and the claim is true.
        //
        // The access check therefore runs inside the transaction. It is a read that writes nothing, and
        // a refusal rolls back an empty transaction — the same cost as refusing outside it, minus the
        // second read.
        async Task<Result<SaleWriteResult>> WriteDrawerAsync(CancellationToken ct)
        {
            var vaultResult = await VaultAccess.FindWritableAsync(context, currentUser, request.VaultId, ct);
            if (vaultResult.IsFailure)
                return Result.Failure<SaleWriteResult>(vaultResult.Error);

            // A fiş happens at a counter: it hands metal over, takes banknotes, and prices its stock
            // against the store the seller is standing in. A bank account has no store to check a product
            // against and nobody standing at it — and the card tender on this same fiş names its account
            // itself, on the tender line, so nothing here needs to be one. Refused rather than defaulted,
            // because the store id is what stops a seller selling another branch's stock.
            return vaultResult.Value is { Kind: VaultKind.Drawer, StoreId: { } storeId }
                ? await WriteAsync(request, storeId, ct)
                : Result.Failure<SaleWriteResult>(VaultErrors.NotADrawer);
        }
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

        var accountsChecked = await CheckSettlementAccountsAsync(request, cancellationToken);
        if (accountsChecked.IsFailure)
            return Result.Failure<SaleWriteResult>(accountsChecked.Error);

        var occurredAt = request.OccurredAt ?? timeProvider.GetUtcNow();
        var coins = coinsResult.Value;
        var products = productsResult.Value;

        // The seal this fiş is measured by, resolved once. Whatever the counter typed was declared
        // before the transaction opened — see Handle — so every attempt of this retried lambda reads
        // the same number.
        //
        // A missing rate is not fatal here, unlike in ResolveResidualAsync. A residual has to be
        // sized in something and guessing would invent a debt; a profit column can simply be absent,
        // and refusing the sale would close the counter over a feed outage. What is fatal is
        // something entering the drawer with no cost behind it, and VaultPosting is what refuses it.
        var resolved = await rates.ForAsync(request.Currency, cancellationToken);
        var pureGoldRate = resolved?.Price;

        // Every holding this fiş touches, tracked and in one query, so VaultPosting's Local lookup hits
        // for every line below. Left out, each distinct valuable costs its own round trip while the
        // transaction holds locks the next seller is waiting on — a ten-line fiş, ten of them. The
        // settlement accounts are in it because a card and a havale land in one of those rather than in
        // the drawer the fiş was rung on.
        //
        // BEFORE THE LINES ARE BUILT, NOT AFTER THEM. These two reads used to sit further down, beside
        // the posting loop they were written for — but BuildItemsAsync asks
        // VaultPosting.CarryingUnitCostAsync for every valuable leaving the drawer, and that reads the
        // position table through the very Local-first lookup these preloads exist to satisfy. Arriving
        // afterwards, they satisfied nothing on the way in: each distinct valuable in the basket seeked
        // its own position row first, and the bulk read then fetched the same rows again. Measured on a
        // remote database — the dev backend talks to <db-host> — where each of those seeks is
        // a full round trip and a fiş is thirteen of them.
        //
        // Read off the request rather than the built tenders, which is what made moving them possible:
        // where a card settles is something the client said, not something building a line works out.
        var touched = request
            .Tenders.Select(t => t.SettlementVaultId)
            .OfType<int>()
            .Append(request.VaultId)
            .Distinct()
            .ToList();

        await context.VaultBalances.Where(b => touched.Contains(b.VaultId)).LoadAsync(cancellationToken);
        // The tenant's position rows go with them, and for the same reason: VaultPositions.ForAsync
        // reads Local first, so without this each distinct valuable costs a second seek of its own —
        // the one table the preloads had been leaving out. One row per valuable per tenant, so the
        // whole set is a few dozen rows.
        await context.VaultAssetPositions.LoadAsync(cancellationToken);

        var itemsResult = await BuildItemsAsync(request, products, coins, pureGoldRate, cancellationToken);
        if (itemsResult.IsFailure)
            return Result.Failure<SaleWriteResult>(itemsResult.Error);

        var tendersResult = await BuildTendersAsync(request, coins, pureGoldRate, cancellationToken);
        if (tendersResult.IsFailure)
            return Result.Failure<SaleWriteResult>(tendersResult.Error);

        var priced = itemsResult.Value;
        var items = priced.Select(p => p.Item).ToList();
        var tenders = tendersResult.Value;

        // After the lines are priced and before anything is written: the check needs the shop's own
        // figures, and those are what building a line works out.
        var policy = CheckPrices(
            priced,
            tenders,
            pureGoldRate,
            request.Currency,
            await ProductPriceGuard.SellerLatitudeAsync(context, currentUser, cancellationToken),
            request.AcceptLoss
        );
        if (policy.IsFailure)
            return Result.Failure<SaleWriteResult>(policy.Error);

        var profit = SaleProfitTotals.Of(pureGoldRate, items, tenders, resolved?.Source);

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
            profit,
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
                movementContext with
                {
                    UnitPrice = item.UnitPrice,
                    Amount = item.LineTotal,
                }
            );

            // Market, even though this line has a standard value of its own: a cost basis is something
            // a valuable acquires on the way IN. What leaves realises against the average the drawer
            // already holds, and letting a sale price set a basis would have it earn its own margin
            // twice — once as item profit on the fiş, once again as position profit in the drawer.
            var posted = await vaultPosting.ApplyAsync(movement, MovementBasis.Market, cancellationToken);
            if (posted.IsFailure)
                return Result.Failure<SaleWriteResult>(posted.Error);
        }

        // ── What arrived ──────────────────────────────────────────────────────
        //
        // Every tender, wherever it lands. A card and a havale used to be skipped here on the grounds
        // that they never reach the çekmece — true, and it left half a shop's lira outside the model
        // that prices every payout: the money existed as a document row and nowhere else, so the
        // average a hurda alımı was measured against was the till's alone.
        //
        // Nothing about the arithmetic changed to admit them. A position is keyed per tenant and per
        // valuable with no vault in its key, so an account's lira join the till's average by arriving,
        // and the seal, the balance and the history all apply as they always did.
        foreach (var tender in tenders)
        {
            var landsIn = tender.SettlementVaultId ?? request.VaultId;

            var movement = VaultMovement.Create(
                landsIn,
                tender.Asset,
                // What the bank actually deposits, which on a store-borne card is less than the figure
                // the seller typed by the cut. See SaleDocumentTender.SettledQuantity.
                tender.SettledQuantity,
                VaultMovementType.SaleTender,
                movementContext with
                {
                    UnitPrice = tender.UnitPrice,
                    Amount = tender.LineAmount,
                }
            );

            // The drawer takes this in at the shop's OWN valuation, not at what it paid. The gap
            // between them is the discount the counter negotiated, and the fiş has already booked it
            // as TenderProfitPureGold — carrying the paid figure in here would earn it a second time
            // when the metal leaves. Null for cash and for anything nothing quotes, and Stamp then
            // falls back to what was paid, which for those is the same number.
            var posted = await vaultPosting.ApplyAsync(
                movement,
                MovementBasis.AtStandard(tender.StandardAmount),
                cancellationToken
            );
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
    private static void MarkSold(
        Product product,
        SaleDocumentItem item,
        SaleDocument document,
        DateTimeOffset occurredAt
    ) => product.MarkSold(item.LineTotal, document.Currency, occurredAt, document.SellerId, document.SellerFullName);

    /// <summary>
    /// Works out which register the residual is carried in, converting it to fine grams when the
    /// seller asked for metal.
    /// </summary>
    /// <remarks>
    /// <para><b>The rate is decided here, never accepted from the client.</b> A client-supplied gram
    /// rate is a record of what the shop was told it was quoted, and this one decides how much metal
    /// a customer owes for years afterwards. For has that decision is <see cref="PureGoldRates"/>'s —
    /// the feed while it can speak, and a figure typed at the counter only in its silence, stamped so
    /// nobody can mistake one for the other.</para>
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

        // Has goes through the one reader; silver does not, and the asymmetry is the point.
        //
        // PureGoldRates is already what this fiş and every drawer movement it writes are sealed by, so
        // asking it here makes the residual the same figure rather than a second answer to the same
        // question twenty-five lines later. Decisively, it is also the only reader that can see the
        // rate the jeweler just typed: reading the feed a second way refused a routine credit fiş
        // carried in has for exactly as long as the feed was quiet, which is the outage this whole
        // branch exists to trade through.
        //
        // Silver is a genuinely different instrument with its own pair, and there is nowhere at the
        // counter to type a silver rate — PureGoldRates quotes has and nothing else. So it keeps the
        // direct read, and keeps refusing when the feed cannot answer. The POS disables completion for
        // that case rather than letting the seller tap into this refusal; see
        // PosScreen.residualUnpriceable.
        var gramRate =
            unit == SettlementUnit.PureGoldGram
                ? (await rates.ForAsync(request.Currency, cancellationToken))?.Price
                : (await exchangeRates.GetMetalGramRateAsync(unit, request.Currency, cancellationToken))?.Price;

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

        var products = await context
            .Products.Where(p => ids.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, cancellationToken);

        var seen = new HashSet<int>(ids.Count);

        foreach (var id in ids)
        {
            if (!products.TryGetValue(id, out var product))
                return Result.Failure<Dictionary<int, Product>>(SaleErrors.ProductNotFound(id));

            // A Product row is one physical piece, so a second line is the same ring sold twice — it
            // would take the price twice and mark the product sold once. Asked of a set rather than
            // by counting the list again per line: this loop runs inside the write transaction, while
            // the drawer's rows are locked, and a forty-piece basket was doing sixteen hundred
            // comparisons there to answer what one Add answers.
            if (!seen.Add(id))
                return Result.Failure<Dictionary<int, Product>>(SaleErrors.ProductListedTwice(product.Code));

            if (product.State != ProductState.Active)
                return Result.Failure<Dictionary<int, Product>>(
                    SaleErrors.ProductNotSellable(product.Code, product.State)
                );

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
    /// Every account a tender names exists, is one of this tenant's, and is open for business.
    /// </summary>
    /// <remarks>
    /// <para>Returns nothing but a verdict. Whether an account may <i>hold</i> what is being sent to
    /// it is <see cref="Vault.Holds"/>, and that is asked by <c>VaultPosting</c> — the single writer —
    /// rather than here: it was written at two of the six posting paths and forgotten at four.</para>
    ///
    /// <para><b>Kind is checked here, not by the foreign key.</b> A column cannot say "a vault, but
    /// only a bank one", and a card that settled into a çekmece would put the same money in the drawer
    /// twice — once as this tender and once as whatever the counter physically took.</para>
    ///
    /// <para><b>Tracked, deliberately.</b> These are the rows <c>VaultPosting.VaultOfAsync</c> then
    /// finds in <c>Local</c>, so the kind rule costs no second read. Nothing writes to them.</para>
    /// </remarks>
    private async Task<Result> CheckSettlementAccountsAsync(
        CompleteSaleDocumentCommand request,
        CancellationToken cancellationToken
    )
    {
        var ids = request.Tenders.Select(t => t.SettlementVaultId).OfType<int>().Distinct().ToList();

        if (ids.Count == 0)
            return Result.Success();

        var accounts = await context
            .Vaults
            // Accounts only: a tender names where its money lands, and a drawer is never named — it is
            // the fiş's own, carried on the document. An id naming one falls out of this and is
            // refused below, which is the answer that read is for.
            .BankAccounts()
            .Where(v => ids.Contains(v.Id))
            .ToDictionaryAsync(v => v.Id, cancellationToken);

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

    /// <summary>
    /// A line, and the two figures the shop judges its price against.
    /// </summary>
    /// <remarks>
    /// The lines travel beside the item rather than being read back off it, because the item stores
    /// its basis in fine grams at three decimals and the price was agreed in money: multiplying those
    /// grams back by the rate produces a label a few lira away from the one the POS printed from the
    /// same product, which at zero latitude is the difference between a sale and a refusal.
    /// </remarks>
    private readonly record struct PricedItem(SaleDocumentItem Item, PriceLines Lines);

    private async Task<Result<List<PricedItem>>> BuildItemsAsync(
        CompleteSaleDocumentCommand request,
        Dictionary<int, Product> products,
        IReadOnlyDictionary<int, GoldCoin> coins,
        decimal? pureGoldRate,
        CancellationToken cancellationToken
    )
    {
        var items = new List<PricedItem>(request.Items.Count);
        var costCtx = await ProductCostRatesAsync(request, products, cancellationToken);

        foreach (var input in request.Items)
        {
            if (input.ProductId is { } productId)
            {
                var product = products[productId];

                // Physics, from the product's own metal, karat and net weight — never from the
                // client, and never from the karat alone: a silver mark converts just as happily and
                // would book the bracelet's 46 g into the shop's gold position. PureMetal answers it
                // for a product exactly as it does for a drawer line.
                items.Add(
                    new PricedItem(
                        SaleDocumentItem.ForProduct(
                            product,
                            input.Price,
                            PureMetal.GoldOf(product),
                            CostingFor(product, pureGoldRate, costCtx)
                        ),
                        ProductPriceGuard.LinesFor(product, pureGoldRate, costCtx)
                    )
                );
                continue;
            }

            if (input.Asset is not { } asset || !asset.IsValid())
                return Result.Failure<List<PricedItem>>(ValuableErrors.InvalidReference(input.Asset?.AssetKey ?? "?"));

            // A çeyrek out of the drawer has no acquisition cost on file, but it does have a price the
            // shop would ordinarily have asked for it. Selling above that is a gain by exactly the rule
            // that makes buying hurda below the shop's own milyem one — so it is that rule, on the Sell
            // side.
            var standard = await StandardValueAsync(
                asset,
                input.Quantity,
                ValuationSide.Sell,
                request.Currency,
                cancellationToken
            );

            var pureGold = PureMetal.GoldOf(asset, input.Quantity, coins);

            // What the drawer paid, asked of the writer that is about to relieve this very metal.
            // VaultPosting caches its answer for the unit of work, so the figure this line is costed
            // against and the figure the movement is relieved at are one read rather than two.
            var carrying = await vaultPosting.CarryingUnitCostAsync(asset, cancellationToken);

            items.Add(
                new PricedItem(
                    SaleDocumentItem.ForValuable(
                        asset,
                        input.Pricing,
                        pureGold,
                        // The board below is still the yellow line and still prints under the row; it
                        // is a plan, and a plan is not a cost.
                        LineCosting.FromVault(pureGoldRate, carrying, input.Quantity),
                        input.Description?.Trim()
                    ),
                    // The standard is the shop's price list, so it is the yellow line and the seller's
                    // latitude widens it — the exact mirror of the tender side below. Passing it as the
                    // red line instead is what refused a çeyrek sold a lira under the shop's own price.
                    PriceLines.ForValuable(asset.Kind, standard.Amount, InMoney(pureGold, pureGoldRate))
                )
            );
        }

        return Result.Success(items);
    }


    /// <summary>
    /// Holds every line to the shop's own figures before the document exists.
    /// </summary>
    /// <remarks>
    /// <para>Here rather than in the validator: the two lines a price is judged against — a piece's
    /// cost, a purchase's standard value — are worked out while the lines are built, and a validator
    /// would have to price the whole basket a second time to see them.</para>
    ///
    /// <para>Money throughout, because money is what the counter agreed and what the seller typed. The
    /// has figures on the lines are converted at the document's own sealed rate, so the comparison is
    /// the one the fiş will report.</para>
    ///
    /// <para><b>The first hard refusal stops the fiş, and every losing line is collected.</b> The two
    /// are not the same question. A refusal is something the seller has to go back and retype, and a
    /// basket refused line by line would have them fixing one price per attempt with a customer
    /// waiting — so the first one is the answer. A loss is something an owner <i>agrees to</i>, and
    /// answering "one of your lines" when three of them lose would ask the same question again on the
    /// very next attempt. So the sweep runs to the end and reports all of them at once.</para>
    /// </remarks>
    private Result CheckPrices(
        List<PricedItem> items,
        List<SaleDocumentTender> tenders,
        decimal? pureGoldRate,
        DisplayCurrency currency,
        decimal latitudePercent,
        bool acceptLoss
    )
    {
        var isOwner = currentUser.IsAnyAdmin;
        var losses = new List<LineLoss>();

        for (var index = 0; index < items.Count; index++)
        {
            var (item, lines) = items[index];
            var ruling = SalePolicy.ForSale(item.LineTotal, lines.Label, lines.Red, latitudePercent, isOwner);

            if (Refuse(ruling, currency, SaleErrors.PriceBelowSellerFloor) is { } error)
                return Result.Failure(error);

            if (ruling.Crossed is { } crossed)
                losses.Add(new LineLoss(SaleLineSide.Item, index, item.LineTotal, crossed));
        }

        for (var index = 0; index < tenders.Count; index++)
        {
            var tender = tenders[index];

            // The same two lines the drawer side of the basket is judged against, read the other way
            // round: the shop's standard is what it would have paid, and the metal is the ceiling.
            var lines = PriceLines.ForValuable(
                tender.Kind,
                tender.StandardAmount,
                InMoney(tender.PureGoldGrams, pureGoldRate)
            );

            var ruling = SalePolicy.ForPurchase(tender.LineAmount, lines.Label, lines.Red, latitudePercent, isOwner);

            if (Refuse(ruling, currency, SaleErrors.PriceAboveSellerCeiling) is { } error)
                return Result.Failure(error);

            if (ruling.Crossed is { } crossed)
                losses.Add(new LineLoss(SaleLineSide.Tender, index, tender.LineAmount, crossed));
        }

        // Asked once, after both sweeps: the owner is agreeing to the fiş, not to a line of it.
        return losses.Count > 0 && !acceptLoss
            ? Result.Failure(SaleErrors.PriceBelowCostNeedsConfirmation(losses))
            : Result.Success();
    }

    /// <summary>Fine grams at the document's sealed rate, or <c>null</c> when the feed had nothing.</summary>
    private static decimal? InMoney(decimal? pureGoldGrams, decimal? pureGoldRate) =>
        pureGoldRate is > 0m and { } rate && pureGoldGrams is { } grams ? grams * rate : null;

    /// <summary>The refusal a ruling earns, or <c>null</c> when the line may stand — or merely loses.</summary>
    /// <remarks>
    /// Refusals only. A <see cref="PriceVerdict.NeedsConfirmation"/> is not a refusal the seller can
    /// do anything about line by line — it is a question about the whole fiş — so it is gathered by
    /// the caller instead of answered here. Written as a switch that falls through it rather than one
    /// that names it, so a verdict added to the enum shows up as a line that may stand rather than as
    /// a silent refusal.
    /// </remarks>
    /// <param name="named">
    /// Builds the refusal that quotes the limit — a floor for a sale, a ceiling for a purchase. Used
    /// only when <see cref="PriceRuling.Limit"/> is set; the policy withholds it whenever the binding
    /// line was the cost, so this never has a confidential figure to print.
    /// </param>
    private static Error? Refuse(PriceRuling ruling, DisplayCurrency currency, Func<decimal, string, Error> named) =>
        ruling switch
        {
            { Verdict: PriceVerdict.Refused, Limit: { } limit } => named(limit, currency.ToString()),
            { Verdict: PriceVerdict.Refused } => SaleErrors.PriceOutsideSellerLatitude,
            _ => null,
        };


    /// <summary>
    /// What a barcoded piece cost the shop, and what it was meant to fetch — both in fine gold.
    /// </summary>
    /// <remarks>
    /// <b>Two routes, and the short one carries no rate.</b> A gram-based gold piece is costed from its
    /// own milyem: <c>(0,100 + 0,585) × 2,00 = 1,370</c>, exact, whatever gold is doing that morning. A
    /// silver piece or a fixed-cost one has no has weight of its own, so its money cost crosses at the
    /// fiş's sealed rate — and comes back null when the feed had nothing to say, which is what
    /// <c>SaleDocument.UncostedLineCount</c> then reports rather than hiding.
    /// </remarks>
    private static LineCosting CostingFor(Product product, decimal? pureGoldRate, PriceCalculationContext? costCtx)
    {
        var cost =
            ProductCost.PureGoldOf(product)
            ?? SaleProfitMath.InPureGold(
                costCtx is null ? null : ProductEnrichment.CostOf(product, costCtx),
                pureGoldRate
            );

        return new LineCosting(pureGoldRate, cost, ProductCost.TargetPureGoldOf(cost, product.ProfitMargin));
    }

    /// <summary>
    /// The rate board the money-costed pieces need, or <c>null</c> when this basket holds none.
    /// </summary>
    /// <remarks>
    /// Two service calls, skipped entirely on the overwhelmingly common fiş — a gram-based gold piece
    /// answers its own cost from its milyem. Asked once here rather than per line, so a ten-ring basket
    /// does not ask ten times.
    /// </remarks>
    private async Task<PriceCalculationContext?> ProductCostRatesAsync(
        CompleteSaleDocumentCommand request,
        Dictionary<int, Product> products,
        CancellationToken cancellationToken
    )
    {
        var needsRates = request
            .Items.Where(i => i.ProductId is not null)
            .Any(i => ProductCost.PureGoldOf(products[i.ProductId!.Value]) is null);

        if (!needsRates)
            return null;

        var metals = await exchangeRates.GetMetalRatesAsync(request.Currency, cancellationToken);
        var conversions = await exchangeRates.GetConversionRatesAsync(request.Currency, cancellationToken);

        return new PriceCalculationContext(metals, request.Currency, conversions);
    }

    private async Task<Result<List<SaleDocumentTender>>> BuildTendersAsync(
        CompleteSaleDocumentCommand request,
        IReadOnlyDictionary<int, GoldCoin> coins,
        decimal? pureGoldRate,
        CancellationToken cancellationToken
    )
    {
        var tenders = new List<SaleDocumentTender>(request.Tenders.Count);

        foreach (var input in request.Tenders)
        {
            var asset = input.Asset;

            if (!asset.IsValid())
                return Result.Failure<List<SaleDocumentTender>>(ValuableErrors.InvalidReference(asset.AssetKey));

            var standard = await StandardValueAsync(
                asset,
                input.Quantity,
                ValuationSide.Buy,
                request.Currency,
                cancellationToken
            );

            tenders.Add(
                SaleDocumentTender.Take(
                    input.TenderKind,
                    asset,
                    input.Pricing,
                    PureMetal.GoldOf(asset, input.Quantity, coins),
                    new TenderCosting(pureGoldRate, standard.Amount),
                    standard.RateUsed,
                    input.CardTerms,
                    input.SettlementVaultId,
                    input.Description?.Trim()
                )
            );
        }

        return Result.Success(tenders);
    }

    /// <summary>
    /// What the shop's own rules say this line is worth, and the market figure behind it.
    /// </summary>
    /// <remarks>
    /// <para><b>One call, two answers, and both were already being computed.</b> This used to keep only
    /// <c>RateUsed</c> and throw <c>Amount</c> away — the very figure the counter reads as "bu hurdanın
    /// standart alış değeri 10.374 ₺", and the one the gain on taking it is measured from. Nothing here
    /// costs a query it did not cost before.</para>
    ///
    /// <para>Asked server-side rather than accepted from the client: a client-supplied figure is a
    /// record of what the shop was told it was quoted, and this one decides what the shop books as
    /// profit. A failure is swallowed to <c>null</c> — the price was negotiated and the fiş is valid
    /// without a quote, so a rate feed being down must not stop a sale. It only leaves the line
    /// uncosted, which the document then says out loud.</para>
    /// </remarks>
    private async Task<(decimal? RateUsed, decimal? Amount)> StandardValueAsync(
        ValuableRef asset,
        decimal quantity,
        ValuationSide side,
        DisplayCurrency currency,
        CancellationToken cancellationToken
    )
    {
        var result = await valuation.ValueAsync(asset, quantity, side, currency, cancellationToken);

        return result.IsSuccess ? (result.Value.RateUsed, result.Value.Amount) : (null, null);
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
        {
            // A customer card without an account behind it. `CreateCustomerCommand` opens one with
            // every customer, so this is only ever a card that predates that — and telling the seller
            // "customer not found" about somebody they just picked off a list was a lie the counter
            // could do nothing about. Opening it here is the same thing, a few months late.
            if (!await context.Customers.AnyAsync(c => c.Id == id, cancellationToken))
                return Result.Failure<CurrentAccount?>(CustomerErrors.NotFound(id));

            account = CurrentAccount.Open(id);
            context.CurrentAccounts.Add(account);
        }

        // A closed account only blocks the fiş when the fiş would post to it. A paid-up sale to a
        // customer whose account was closed is an ordinary sale.
        if (!account.IsActive && !totals.IsSettled)
            return Result.Failure<CurrentAccount?>(CurrentAccountErrors.Inactive);

        return Result.Success<CurrentAccount?>(account);
    }
}
