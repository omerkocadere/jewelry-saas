using KuyumSmart.Application.Compliance.Common;
using KuyumSmart.Application.Compliance.Identification;
using KuyumSmart.Application.Counterparties.Common;
using KuyumSmart.Application.CurrentAccounts.Common;
using KuyumSmart.Application.Products.Common;
using KuyumSmart.Application.Sales.Common;
using KuyumSmart.Application.Valuables.Common;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Compliance;
using KuyumSmart.Domain.Counterparties;
using KuyumSmart.Domain.CurrentAccounts;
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
/// <param name="CounterpartyId">Required whenever the document does not settle in full.</param>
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
    int? CounterpartyId,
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
    /// The rate lock the basket was priced under. The fiş is sealed on that same rate copy.
    /// </summary>
    /// <remarks>
    /// <para><b>Required: there is no fiş without one.</b> Priced at one reading and sealed at another,
    /// a document's own rate does not reproduce its prices, and a piece sold at its label with no
    /// margin reports the seconds in between as a loss — and asks its owner to confirm it.</para>
    ///
    /// <para>An id and nothing else. The rates are the server's own copy; a client that could send
    /// them could choose what its sale earned.</para>
    /// </remarks>
    Guid RateLockId,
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
    IReadOnlyList<EnteredPureGoldRate>? EnteredPureGoldRates = null,
    /// <summary>
    /// The identification taken for this customer after the counter was asked for one (MASAK, Tedbirler Yön. md. 5/2):
    /// the id of what <c>RecordIdentityVerification</c> returned. Null until asked.
    /// </summary>
    int? IdentityVerificationId = null,
    /// <summary>
    /// The seller's answer to "are these transactions linked?", sent when the counter asked. Null until asked.
    /// </summary>
    LinkedAnswer? LinkedAnswer = null
) : ICommand<int>, ITenantScoped, ICacheInvalidating, IRateLocked
{
    // Completing a fiş is how a sale comes to be: the sales and profit reports read the lines of
    // completed fişler (SoldLines, GetProfitReportQuery), and the tenant report counts the pieces that
    // left the shelf. Nothing caches the documents themselves — a fiş list is a live thing a seller
    // refreshes while working.
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags =>
        [CacheTags.SalesReport, CacheTags.TenantReport, CacheTags.ProfitReport];

    // The marker's id is optional because a price may be asked live; a fiş's is not, so the property
    // above is not nullable and this is the only place the two meet.
    Guid? IRateLocked.RateLockId => RateLockId;

    /// <summary>Whether these lines leave anything on the customer's account.</summary>
    /// <remarks>
    /// <para>Answered from the request, before any line is built, because the fiş's kind depends on
    /// it — a register named for a debt that does not exist constrains nothing. It is the same
    /// arithmetic the built lines are folded by (<see cref="SaleItemInput.Pricing"/>,
    /// <see cref="CardSettlement"/>), so it cannot disagree with <c>SaleTotals.Of</c> later on.</para>
    ///
    /// <para>Internal, so it never reaches the wire or the OpenAPI document.</para>
    /// </remarks>
    internal bool LeavesResidual =>
        Items.Sum(item => item.Pricing.Amount) != Tenders.Sum(tender => tender.Settlement.Net);
}

internal sealed class CompleteSaleDocumentCommandHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    IValuationService valuation,
    IGoldCoinCatalog coinCatalog,
    IExchangeRateService exchangeRates,
    VaultPosting vaultPosting,
    FineGramRates rates,
    Valuer valuer,
    TimeProvider timeProvider,
    IComplianceScreening screening,
    LiraValuation liraValuation,
    IdentificationGate identification,
    ILogger<CompleteSaleDocumentCommandHandler> logger
) : ICommandHandler<CompleteSaleDocumentCommand, int>
{
    public async Task<Result<int>> Handle(CompleteSaleDocumentCommand request, CancellationToken cancellationToken)
    {
        if (request.Items.Count == 0 && request.Tenders.Count == 0)
            return Result.Failure<int>(SaleErrors.Empty);

        // The card rule before anything reads the card: a seller naming a supplier's card gets the answer they get for one
        // that is not there. Asked later, the screening and the identification below would answer the two differently —
        // a missing rate refuses a card that is not there (it may be a customer) and lets a supplier's through to a 404 —
        // and the ids of supplier cards could be told apart.
        if (request.CounterpartyId is { } namedCard)
        {
            var visible = await CounterpartyAccess.EnsureVisibleAsync(
                context,
                currentUser,
                namedCard,
                cancellationToken
            );
            if (visible.IsFailure)
                return Result.Failure<int>(visible.Error);
        }

        // A fiş that names a customer is screened before anything is written: a match holds the sale for the owner
        // (6415 md. 13/1 — no transaction with a listed person). Out here, not in WriteDrawerAsync: the screening may
        // ask MASAK, and the transaction below is replayed on a transient fault. A fiş already written under this lock
        // is the same request sent again and is answered with that fiş, unscreened — it went through when it was sent.
        if (request.CounterpartyId is { } counterpartyId && await WrittenUnderLockAsync(cancellationToken) is null)
        {
            var held = await screening.ScreenAsync(
                currentUser.TenantId!.Value,
                counterpartyId,
                ScreeningTrigger.SaleCompletion,
                cancellationToken
            );
            if (held)
                return Result.Failure<int>(ComplianceErrors.ApprovalRequired);
        }

        // The fiş's lira factor, read once and outside the transaction: under the rate lock, so it is the rate the
        // basket was priced at. A foreign-currency fiş without one cannot be judged against a threshold set in lira.
        // A supplier's card is never asked for identification, so a missing rate does not stop its fiş — a dollar fiş to a
        // wholesaler does not wait on a dollar rate it has no use for. Its value is still written when it is known.
        var liraFactor = await liraValuation.FactorAsync(request.Currency, cancellationToken);
        if (liraFactor is null && await identification.AppliesToAsync(request.CounterpartyId, cancellationToken))
            return Result.Failure<int>(ComplianceErrors.RateUnavailable);

        // The seal: one has gram rate for the whole fiş, asked once. Every profit figure on the
        // document and on each of its lines is computed against this number, so that the item side and
        // the tender side cannot be priced off two different instants and leave the document's own
        // arithmetic not adding up.
        //
        // And it is the rate the basket was priced at. RateLockBehaviour pinned this request's rate
        // service to the copy the command's lock holds before this handler was called, so the board,
        // the standard values and a piece's cost rates below all read that copy and never a newer one.
        // Nothing here asks for the lock: reading the rates is what honours it.
        //
        // What the counter typed is declared first, and FineGramRates decides which figure actually
        // stands — it never reads these while the feed can speak. Declaring has to happen before the
        // board is built: the Valuer reads the same FineGramRates instance, so a figure declared here
        // reaches every leg of the fiş on its own.
        //
        // OUTSIDE THE TRANSACTION, AND THAT IS THE POINT. This used to sit inside WriteAsync, which
        // ExecuteInTransactionAsync retries: the first attempt declared and then resolved, and the
        // second attempt declared again over a currency already settled for this unit of work.
        // FineGramRates refuses that now, so left where it was, a deadlock retry — a transient fault
        // the customer never sees — would have thrown out of a sale that was about to succeed.
        // Declared once, before any attempt, a retry re-reads nothing and changes nothing.
        foreach (var entered in request.EnteredPureGoldRates ?? [])
            rates.Declare(entered.Currency, entered.Rate);

        Result<SaleWriteResult> written;
        try
        {
            written = await context.ExecuteInTransactionAsync(WriteDrawerAsync, cancellationToken);
        }
        catch (DbUpdateException)
        {
            // Two copies of this request overlapped: both passed the check below, and the one-fiş-per-lock
            // index let the other write first. That fiş is this request's answer too. Any other failed
            // save finds no fiş under the lock and stays the failure it was.
            if (await WrittenUnderLockAsync(cancellationToken) is not { } documentId)
                throw;

            return Result.Success(documentId);
        }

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
            // The counter opens one rate lock per basket, so a fiş already under this lock is this same
            // request sent again — a phone that lost the response, or the execution strategy replaying a
            // commit whose acknowledgement was lost. It is answered with that fiş, not a second one.
            if (await WrittenUnderLockAsync(ct) is { } documentId)
                return Result.Success(new SaleWriteResult(documentId, []));

            var vaultResult = await VaultAccess.FindWritableAsync(context, currentUser, request.VaultId, ct);
            if (vaultResult.IsFailure)
                return Result.Failure<SaleWriteResult>(vaultResult.Error);

            // A fiş happens at a counter: it hands metal over, takes banknotes, and prices its stock
            // against the store the seller is standing in. A bank account has no store to check a product
            // against and nobody standing at it — and the card tender on this same fiş names its account
            // itself, on the tender line, so nothing here needs to be one. Refused rather than defaulted,
            // because the store id is what stops a seller selling another branch's stock.
            return vaultResult.Value is { Kind: VaultKind.Drawer, StoreId: { } storeId }
                ? await WriteAsync(request, storeId, liraFactor, ct)
                : Result.Failure<SaleWriteResult>(VaultErrors.NotADrawer);
        }

        Task<int?> WrittenUnderLockAsync(CancellationToken ct) =>
            context
                .SaleDocuments.Where(d => d.RateLockId == request.RateLockId)
                .Select(d => (int?)d.Id)
                .FirstOrDefaultAsync(ct);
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
        decimal? liraFactor,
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

        // What kind of fiş this is, decided over every leg at once — the pieces off the shelf, the
        // valuables off the drawer, the tenders, and the register the residual is carried in. Refused
        // here rather than in the validator because a product's pricing mode is a row in the database
        // and the validator has not loaded one; the POS warns the seller long before either.
        var kindResult = Classify(request, products);
        if (kindResult.IsFailure)
            return Result.Failure<SaleWriteResult>(kindResult.Error);

        var kind = kindResult.Value;

        // The board this fiş is measured by, resolved once: the market's has altın and has gümüş rates
        // and the shop's own multipliers, frozen so that no two legs of one document are priced off
        // two readings. The document board, never the holdings one: the shop's own has fiyatı counts
        // what is in its drawers and seals no fiş, so the label, the floor under it, the has of the
        // money and the profit all work off the one rate. Whatever the counter typed was declared
        // before the transaction opened — see Handle — because building a board closes
        // FineGramRates.Declare for every currency.
        //
        // A missing rate is not fatal here, unlike in ResolveResidual. A residual has to be sized
        // in something and guessing would invent a debt; a profit figure can simply be absent — the
        // fiş says it was not computed — and refusing the sale would close the counter over a feed
        // outage.
        var settlement = new FineSettlement(kind.ToFineMetal(), await valuer.DocumentBoardAsync(cancellationToken));

        var goldRate = settlement.Board.RateFor(FineMetal.Gold, request.Currency);
        var pureGoldRate = goldRate?.Price;

        // Every holding this fiş touches, tracked and in one query, so VaultPosting's Local lookup hits
        // for every line below. Left out, each distinct valuable costs its own round trip while the
        // transaction holds locks the next seller is waiting on — a ten-line fiş, ten of them. The
        // settlement accounts are in it because a card and a havale land in one of those rather than in
        // the drawer the fiş was rung on.
        //
        // Read off the request rather than the built tenders: where a card settles is something the
        // client said, not something building a line works out.
        var touched = request
            .Tenders.Select(t => t.SettlementVaultId)
            .OfType<int>()
            .Append(request.VaultId)
            .Distinct()
            .ToList();

        await vaultPosting.LoadBalancesAsync(touched, cancellationToken);

        var itemsResult = await BuildItemsAsync(request, products, coins, settlement, cancellationToken);
        if (itemsResult.IsFailure)
            return Result.Failure<SaleWriteResult>(itemsResult.Error);

        var tendersResult = await BuildTendersAsync(request, coins, settlement, cancellationToken);
        if (tendersResult.IsFailure)
            return Result.Failure<SaleWriteResult>(tendersResult.Error);

        var priced = itemsResult.Value;
        var items = priced.Select(p => p.Item).ToList();
        var tenders = tendersResult.Value;

        // The same fold SaleDocument.Complete applies to these same lines, asked here because the
        // customer and the residual have to be settled before the document exists.
        var totals = SaleTotals.Of(items, tenders);

        if (!totals.IsSettled && request.CounterpartyId is null)
            return Result.Failure<SaleWriteResult>(SaleErrors.CounterpartyRequiredForCredit);

        // The card's account, before the identification: the card rule was asked on the way in, and a card deleted since
        // is "not found" here rather than asked for an identity.
        var accountResult = await FindAccountAsync(request.CounterpartyId, totals, cancellationToken);
        if (accountResult.IsFailure)
            return Result.Failure<SaleWriteResult>(accountResult.Error);

        var account = accountResult.Value;

        // Identification (Tedbirler Yön. md. 5/1-b, 5/2, 22): judged on the built lines, before anything is written.
        var tenantId = currentUser.TenantId!.Value;
        var (amountTry, side) = liraFactor is { } factor
            ? LiraValuation.OfFis(
                totals.ItemsTotal,
                tenders.Select(t => (t.LineAmount, t.ChargedAmount)),
                items.Sum(i => i.PureGoldGrams),
                tenders.Sum(t => t.PureGoldGrams),
                factor
            )
            : (0m, TransactionSide.Gave);
        var identified = await identification.CheckAsync(
            new IdentificationRequest(
                request.CounterpartyId,
                IdentifiedSource.Fis,
                side,
                amountTry,
                occurredAt,
                request.IdentityVerificationId,
                request.LinkedAnswer
            ),
            cancellationToken
        );
        if (identified.IsFailure)
            return Result.Failure<SaleWriteResult>(identified.Error);

        var residualResult = ResolveResidual(request, totals, settlement.Board);
        if (residualResult.IsFailure)
            return Result.Failure<SaleWriteResult>(residualResult.Error);

        var residual = residualResult.Value;

        // What the two of them left between them, in the fiş's own metal and at this moment — a
        // receivable is has that arrived, a payable has that left. A debt carried in grams is already
        // the answer; one carried in money converts at the same board every other leg did.
        var seal = new SaleSeal(
            PureGoldRate: pureGoldRate,
            PureGoldRateSource: goldRate?.Source,
            PureSilverRate: kind == SaleKind.Silver ? settlement.RateIn(request.Currency)?.Price : null,
            CurrentAccountFineValue: settlement.OfResidual(residual.Unit, residual.Amount)
        );

        var documentNo = await SaleDocumentNumbering.NextAsync(context, tenantId, occurredAt.Year, cancellationToken);

        var counterContext = new SaleDocumentContext(occurredAt, currentUser.UserId, currentUser.FullName);

        var document = SaleDocument.Complete(
            documentNo,
            storeId,
            request.VaultId,
            request.CounterpartyId,
            request.Currency,
            kind,
            items,
            tenders,
            residual,
            seal,
            counterContext,
            identified.Value.Stamp,
            request.Notes?.Trim(),
            request.RateLockId
        );

        context.SaleDocuments.Add(document);
        await context.SaveChangesAsync(cancellationToken);

        // The identification is spent by the fiş that wrote it — in this same transaction, so a refusal further down
        // (a price below cost, a drawer short) takes the mark back with the rest and the verification stays usable. A
        // conditional UPDATE: a concurrent transaction that read the same verification as usable loses here.
        var spent = await identification.SpendAsync(
            identified.Value,
            request.CounterpartyId,
            IdentifiedSource.Fis,
            document.Id,
            cancellationToken
        );
        if (spent.IsFailure)
            return Result.Failure<SaleWriteResult>(spent.Error);

        // The fiş is a transaction on the drawer it was rung on, whatever it moves there: a sale paid
        // wholly by card lands at the bank, and the drawer's history still lists it.
        var rungOn = await vaultPosting.EnsureTransactionAsync(
            request.VaultId,
            VaultSourceKind.SaleDocument,
            document.Id,
            occurredAt,
            cancellationToken
        );

        // What each line was worth stays on the document; the drawer is told only what moved.
        var movementContext = new VaultMovementContext(occurredAt, currentUser.UserId, currentUser.FullName);

        // ── What left the drawer ──────────────────────────────────────────────
        foreach (var item in items)
        {
            if (item.Asset is not { } asset)
            {
                MarkSold(products[item.ProductId!.Value], item, document, occurredAt);
                continue;
            }

            var movement = VaultMovement.Create(
                rungOn,
                asset,
                item.Quantity,
                VaultMovementType.SaleItemOut,
                movementContext
            );

            var posted = await vaultPosting.ApplyAsync(movement, cancellationToken);
            if (posted.IsFailure)
                return Result.Failure<SaleWriteResult>(posted.Error);
        }

        // ── What arrived ──────────────────────────────────────────────────────
        //
        // Every tender, wherever it lands. A card and a havale never reach the çekmece; they land in the
        // bank account they settle into, which is a vault like the till — so the lira at the bank is
        // on the shop's books as surely as the lira in the drawer, with a balance and a history of its
        // own.
        foreach (var tender in tenders)
        {
            // The account a card settles into gets the fiş as a transaction of its own; one account
            // taking two tenders of it finds the one the first opened, and cash finds rungOn.
            var landsIn = await vaultPosting.EnsureTransactionAsync(
                tender.SettlementVaultId ?? request.VaultId,
                VaultSourceKind.SaleDocument,
                document.Id,
                occurredAt,
                cancellationToken
            );

            var movement = VaultMovement.Create(
                landsIn,
                tender.Asset,
                // What the bank actually deposits, which on a store-borne card is less than the figure
                // the seller typed by the cut. See SaleDocumentTender.SettledQuantity.
                tender.SettledQuantity,
                VaultMovementType.SaleTender,
                movementContext
            );

            var posted = await vaultPosting.ApplyAsync(movement, cancellationToken);
            if (posted.IsFailure)
                return Result.Failure<SaleWriteResult>(posted.Error);
        }

        // ── What is left between the two of them ──────────────────────────────
        if (account is not null && !totals.IsSettled)
            await PostResidual(account, document, totals, residual, occurredAt, cancellationToken);

        // ── The price, judged last ────────────────────────────────────────────
        //
        // After every other refusal this fiş can meet, and before the commit: nothing above depends on
        // what a piece cost, so by the time the price is judged the fiş is one the shop would complete,
        // and a request that passes here is a sale. Judged first, as it used to be, the answer to a
        // probe was a choice between two refusals that wrote nothing — a staff price under cost was
        // refused, one at or above cost met "no customer for credit" or an empty drawer instead — and
        // a seller could binary-search a piece's cost, and so its işçilik, without selling it. Now the
        // only way past the check is to sell the piece. A refusal here rolls back the transaction, the
        // document and its number with it. What a refusal below cost still says, it says by design —
        // see docs/auth/ROLES-AND-VISIBILITY.md.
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

        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Two sellers moved this drawer at once, or sold the same piece (Product.State is a concurrency
            // token), and this one lost the race. Retry, do not merge — what this handler read is stale,
            // and a retry re-checks the piece and says it is sold.
            return Result.Failure<SaleWriteResult>(VaultErrors.BalanceChanged);
        }

        return Result.Success(new SaleWriteResult(document.Id, products.Values));
    }

    /// <summary>
    /// Keeps <c>Product.Sold*</c> in step with the document.
    /// </summary>
    /// <remarks>
    /// <b>Deliberate duplication.</b> The reports read the lines of completed fişler (<c>SoldLines</c>),
    /// not these fields; the product card still carries its sale — the product list filters by
    /// <c>SoldAt</c>, and the product page, the scan and the product export say when the piece went, for
    /// what and by whom — so a piece answers "sold?" without a join to the fiş that sold it.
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
    /// a customer owes for years afterwards. It is read off the fiş's own board — the one every other
    /// leg was valued on, built for has altın through <see cref="FineGramRates"/> and so the only
    /// reader that can see a rate the jeweler typed while the feed was silent.</para>
    ///
    /// <para>Unlike a line price, a missing rate is <b>fatal</b> here rather than swallowed. A line
    /// with no quote falls back to a price the seller types; there is nothing to type here, and
    /// guessing would invent a debt in the wrong size. There is nowhere at the counter to type a
    /// silver rate, so a gümüş debt keeps refusing while the feed is quiet; the POS disables
    /// completion for that case rather than letting the seller tap into this refusal — see
    /// <c>PosScreen.residualUnpriceable</c>.</para>
    ///
    /// <para><b>The metal needs no check against the fiş's own.</b> A debt carried in grams names its
    /// metal, and <see cref="Classify"/> has already refused a document whose residual disagrees with
    /// the rest of it.</para>
    ///
    /// <para><b>Money too little to be a centigram is refused</b>, not posted as an entry of nothing —
    /// <see cref="LedgerResidual.IsNothingOnTheLedger"/>.</para>
    /// </remarks>
    private static Result<LedgerResidual> ResolveResidual(
        CompleteSaleDocumentCommand request,
        SaleTotals totals,
        ValuationBoard board
    )
    {
        var money = request.Currency.ToSettlementUnit();
        var unit = request.CurrentAccountUnit ?? money;

        // A settled fiş carries nothing, so the register is a decision about nothing. Recorded as the
        // document's own money so a statement never reads a gram debt of zero.
        if (totals.IsSettled)
            return Result.Success(LedgerResidual.InMoney(money, 0m));

        if (unit.ToFineMetal() is not { } metal)
        {
            // Another currency would need a second conversion and a second rate, and the document's
            // own totals would no longer explain the entry. Refused rather than converted.
            return unit == money
                ? Result.Success(LedgerResidual.InMoney(money, totals.CurrentAccountAmount))
                : Result.Failure<LedgerResidual>(SaleErrors.ResidualCurrencyMismatch);
        }

        if (board.RateFor(metal, request.Currency) is not { Price: > 0m } rate)
        {
            return Result.Failure<LedgerResidual>(
                metal == FineMetal.Silver
                    ? ExchangeRateErrors.SilverRateUnavailable
                    : ExchangeRateErrors.GoldRateUnavailable
            );
        }

        var inMetal = LedgerResidual.InMetal(unit, totals.CurrentAccountAmount, rate.Price);

        return inMetal.IsNothingOnTheLedger
            ? Result.Failure<LedgerResidual>(SaleErrors.ResidualTooSmallForMetal)
            : Result.Success(inMetal);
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
    /// Which kind of fiş the whole basket is — or <see cref="SaleErrors.MixedKinds"/>.
    /// </summary>
    /// <remarks>
    /// <para><b>All four sources, every time.</b> <c>SaleKinds.Of</c> takes a flat list of per-leg
    /// constraints, so a source left out does not fail to compile — it silently answers the wrong
    /// kind. A fiş of banknotes whose debt is carried in has gümüş would read as a gold fiş with the
    /// residual forgotten, and its lira would be valued at the gold rate. So the pieces, the drawer
    /// valuables, the tenders and the residual's register are all fed, here, in one expression.</para>
    ///
    /// <para><b>The residual's register counts only when there is a residual.</b> A fully paid fiş
    /// leaves nothing to carry, so whatever unit the request names describes no debt — the POS keeps
    /// the seller's last toggle, and a paid-up silver fiş once tapped to "gram altın" must not be
    /// refused as mixed. <see cref="ResolveResidual"/> ignores the unit on a settled fiş for the same
    /// reason. An absent unit is the document's own money, which constrains nothing.</para>
    /// </remarks>
    internal static Result<SaleKind> Classify(
        CompleteSaleDocumentCommand request,
        IReadOnlyDictionary<int, Product> products
    ) =>
        SaleKinds.Of([
            .. request.Items.Select(item =>
                item switch
                {
                    { ProductId: { } id } => SaleKinds.OfProduct(products[id].PricingMode, products[id].MetalType),
                    { Kind: { } valuable } => SaleKinds.OfValuable(valuable),
                    _ => null,
                }
            ),
            .. request.Tenders.Select(tender => SaleKinds.OfTender(tender.TenderKind)),
            request.LeavesResidual
                ? SaleKinds.OfResidualUnit(request.CurrentAccountUnit ?? request.Currency.ToSettlementUnit())
                : null,
        ]);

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
    /// The lines travel beside the item rather than being read back off it: the price policy is a
    /// judgement in money against the shop's own label and standard, and the item stores neither —
    /// it stores what the line was worth in has, which is a different question.
    /// </remarks>
    private readonly record struct PricedItem(SaleDocumentItem Item, PriceLines Lines);

    private async Task<Result<List<PricedItem>>> BuildItemsAsync(
        CompleteSaleDocumentCommand request,
        Dictionary<int, Product> products,
        IReadOnlyDictionary<int, GoldCoin> coins,
        FineSettlement settlement,
        CancellationToken cancellationToken
    )
    {
        var items = new List<PricedItem>(request.Items.Count);
        var pureGoldRate = settlement.Board.RateFor(FineMetal.Gold, request.Currency)?.Price;
        var costCtx = await ProductCostRatesAsync(request, products, cancellationToken);
        var conversions = await FixedCostConversionsAsync(request, products, cancellationToken);

        foreach (var input in request.Items)
        {
            if (input.ProductId is { } productId)
            {
                var product = products[productId];

                items.Add(
                    new PricedItem(
                        product.PricingMode == PricingMode.FixedCost
                            // A watch earns money in the currency it was bought in, so it is costed
                            // against that — never crossed into has.
                            ? SaleDocumentItem.ForFixedCostProduct(
                                product,
                                input.Price,
                                request.Currency,
                                conversions.GetValueOrDefault(
                                    product.FixedCostCurrency ?? request.Currency,
                                    NoConversions
                                )
                            )
                            // Physics, from the product's own metal, karat and net weight — never from
                            // the client, and never from the karat alone: a silver mark converts just as
                            // happily and would book the bracelet's 46 g into the shop's gold position.
                            // The has value is the piece's own milyem and işçilik, with no rate in it.
                            : SaleDocumentItem.ForProduct(
                                product,
                                input.Price,
                                PureMetal.GoldOf(product),
                                settlement.OfProduct(product)
                            ),
                        ProductPriceGuard.LinesFor(product, pureGoldRate, costCtx)
                    )
                );
                continue;
            }

            if (input.Asset is not { } asset || !asset.IsValid())
                return Result.Failure<List<PricedItem>>(ValuableErrors.InvalidReference(input.Asset?.AssetKey ?? "?"));

            // What the shop would ordinarily have asked for this — the seller's yellow line. A price
            // judgement only: what the line earns is its has value against what came in for it.
            var standard = await StandardValueAsync(
                asset,
                input.Quantity,
                ValuationSide.Sell,
                request.Currency,
                cancellationToken
            );

            var pureGold = PureMetal.GoldOf(asset, input.Quantity, coins);

            items.Add(
                new PricedItem(
                    SaleDocumentItem.ForValuable(
                        asset,
                        input.Pricing,
                        pureGold,
                        settlement.Of(asset, input.Quantity),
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

    /// <summary>No factor for anything — what a fixed-cost line is given when nothing could be read.</summary>
    /// <remarks>
    /// Still enough for the commonest case: a piece costed in the document's own currency never looks a
    /// factor up (<see cref="FixedCostProfit.Of"/>), so it reports its profit during an outage too.
    /// </remarks>
    private static readonly IReadOnlyDictionary<DisplayCurrency, decimal?> NoConversions =
        new Dictionary<DisplayCurrency, decimal?>();

    /// <summary>
    /// Conversion factors into each cost currency this basket's fixed-cost pieces were bought in.
    /// </summary>
    /// <remarks>
    /// <para><b>Into the cost currency, not into the document's.</b> A watch bought for 100 € and sold
    /// for ₺9.000 earned what ₺9.000 is in euros, less 100 € — so the factor needed is lira→euro, which
    /// is <c>GetConversionRatesAsync(EUR)</c>. The product-pricing context beside this one converts the
    /// other way and cannot answer it.</para>
    ///
    /// <para>Asked once per distinct currency and only where it differs from the document's: a ₺ watch
    /// sold in ₺ costs no read at all, and a basket of five € watches costs one.</para>
    /// </remarks>
    private async Task<
        IReadOnlyDictionary<DisplayCurrency, IReadOnlyDictionary<DisplayCurrency, decimal?>>
    > FixedCostConversionsAsync(
        CompleteSaleDocumentCommand request,
        Dictionary<int, Product> products,
        CancellationToken cancellationToken
    )
    {
        var currencies = request
            .Items.Where(i => i.ProductId is not null)
            .Select(i => products[i.ProductId!.Value])
            .Where(p => p.PricingMode == PricingMode.FixedCost)
            .Select(p => p.FixedCostCurrency)
            .OfType<DisplayCurrency>()
            .Where(c => c != request.Currency)
            .Distinct();

        var tables = new Dictionary<DisplayCurrency, IReadOnlyDictionary<DisplayCurrency, decimal?>>();

        foreach (var currency in currencies)
            tables[currency] = await exchangeRates.GetConversionRatesAsync(currency, cancellationToken);

        return tables;
    }

    /// <summary>
    /// Holds every line to the shop's own figures before the document is committed.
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

            // No label means no rate to price the piece by, and then the policy has no line to hold a
            // price to — so nothing would stop ₺0,00. Asked of every role, and before the policy: it
            // depends on no cost, and says nothing about one.
            if (item.ProductId is not null && lines.Label is null && item.LineTotal == 0m)
                return Result.Failure(SaleErrors.UnlabelledPieceAtZero(item.ProductCode));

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
        FineSettlement settlement,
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
                    settlement,
                    standard.Amount,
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
    /// <para><b>One call, two answers.</b> <c>Amount</c> is the figure the counter reads as "bu
    /// hurdanın standart alış değeri 10.374 ₺" and the one the price policy holds the agreed price to;
    /// <c>RateUsed</c> is the market quote behind it. Neither is a term of the fiş's profit, which is
    /// measured in has.</para>
    ///
    /// <para>Asked server-side rather than accepted from the client: a client-supplied figure is a
    /// record of what the shop was told it was quoted, and this one decides what the seller may agree
    /// to. A failure is swallowed to <c>null</c> — the price was negotiated and the fiş is valid
    /// without a quote, so a rate feed being down must not stop a sale. The line then simply carries no
    /// standard for the policy to judge it against.</para>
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
        int? counterpartyId,
        SaleTotals totals,
        CancellationToken cancellationToken
    )
    {
        if (counterpartyId is not { } id)
            return Result.Success<CurrentAccount?>(null);

        // Through the card rule: a seller cannot ring a fiş to a supplier's card, which they cannot
        // see either — see CounterpartyAccess. Both lookups ask it, so such a card falls through to
        // "not found" below, the answer the counter gets for it everywhere else.
        var account = await context
            .CurrentAccounts.VisibleTo(currentUser)
            .Include(a => a.Balances)
            .FirstOrDefaultAsync(a => a.CounterpartyId == id, cancellationToken);

        if (account is null)
        {
            // A customer card without an account behind it. `CreateCounterpartyCommand` opens one with
            // every customer, so this is only ever a card that predates that — and telling the seller
            // "customer not found" about somebody they just picked off a list was a lie the counter
            // could do nothing about. Opening it here is the same thing, a few months late.
            if (!await context.Counterparties.VisibleTo(currentUser).AnyAsync(c => c.Id == id, cancellationToken))
                return Result.Failure<CurrentAccount?>(CounterpartyErrors.NotFound(id));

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
