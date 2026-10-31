using KuyumSmart.Tests.TestSupport;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace KuyumSmart.Tests.Architecture;

/// <summary>
/// Whose rows production code reads is said in one place each: the data scope a unit of work runs in, and
/// <c>AcrossTenants()</c> for the one read that crosses tenants. These tests read the sources, so a new way round fails
/// a test run rather than slipping past a review.
/// </summary>
/// <remarks>
/// <para>The sources are read as C# syntax trees, not as text: a call is found however it is spelled — through the
/// static class, under a <c>using static</c>, split across lines — and a comment or a string that merely names one
/// is not a call. <see cref="The_guards_read_syntax_not_spelling"/> holds the evasions each guard must catch.</para>
///
/// <para>Generated output under <c>bin</c> and <c>obj</c> is not source.</para>
/// </remarks>
public class TenancyArchitectureTests
{
    private static readonly string[] ProductionProjects = ["Application", "Infrastructure", "Api"];

    /// <summary>
    /// An unnamed <c>IgnoreQueryFilters()</c> lifts the tenant filter and soft delete together, so a read that wanted
    /// one of them gets both. A read across tenants is <c>AcrossTenants()</c>; one that wants deleted rows is
    /// <c>WithDeleted()</c>.
    /// </summary>
    [Fact]
    public void Production_code_has_no_unnamed_IgnoreQueryFilters()
    {
        var sources = Sources();
        Assert.NotEmpty(sources);

        var offenders = sources.SelectMany(source => UnnamedLifts(source.File, source.Text)).ToList();

        Assert.True(offenders.Count == 0, Describe("an unnamed IgnoreQueryFilters", offenders));
    }

    /// <summary>
    /// Filters are lifted in two places alone, each by the one name it owns: <c>AcrossTenants()</c>
    /// (<c>TenancyQueryExtensions</c>) lifts the tenant filter, refusing every scope but the platform's, and the
    /// soft-delete helpers (<c>QueryableExtensions</c>) lift soft delete. A lift anywhere else — of any filter, by any
    /// key — would read across tenants from a tenant's own request, or past a filter nobody named.
    /// </summary>
    /// <remarks>
    /// One rule covers every way to name a filter: a constant, a <c>using static</c> alias, a variable. A lift outside
    /// the two files fails whatever it names, and the two files' own lifts must name their filter as the constant.
    /// </remarks>
    [Fact]
    public void No_named_tenant_lift_outside_AcrossTenants()
    {
        var sources = Sources();
        Assert.NotEmpty(sources);
        Assert.Superset(LiftHomes.Keys.ToHashSet(), sources.Select(source => source.File).ToHashSet());

        var offenders = sources.SelectMany(source => StrayLifts(source.File, source.Text)).ToList();

        Assert.True(offenders.Count == 0, Describe("a filter lifted outside its helper", offenders));
    }

    /// <summary>
    /// A platform scope reads every tenant. Opened from a tenant's own request it would hand that request the
    /// platform's reach, so a tenant request reaches it only through named lookups that return a fact and nothing of
    /// the request steers: <c>IdentityDirectory</c> (spec §8.6) and the rate snapshot's load. Every other file that
    /// opens one is work no tenant's request runs: a job, a sweep, the seeder, a SuperAdmin's own cookie or request.
    /// </summary>
    /// <remarks>
    /// <para>A scope is opened by <c>InPlatformAsync</c>, or set by naming <c>DataScope.Platform</c>; both count.</para>
    /// <para>The list is exact both ways: a file that stops opening one leaves it, so the list never vouches for code that
    /// is gone.</para>
    /// </remarks>
    [Fact]
    public void Only_the_listed_files_open_a_platform_scope()
    {
        var sources = Sources();
        Assert.NotEmpty(sources);

        var opening = sources
            .Where(source => PlatformScopes(source.File, source.Text).Any())
            .Select(source => source.File)
            .ToHashSet();

        Assert.Equal(PlatformScopeOpeners.Keys.Order(StringComparer.Ordinal), opening.Order(StringComparer.Ordinal));
    }

    /// <summary>
    /// <c>InTenantAsync</c> opens any tenant's scope from an <c>int</c>, so a caller that took the <c>int</c> from a
    /// tenant user's request — its body, its route — would hand that user another tenant's rows. Every member that opens
    /// one, sets one, names one or hands a tenant to a service that opens one is listed with where its tenant comes
    /// from, and a new one fails here until it is listed with its source.
    /// </summary>
    /// <remarks>
    /// <para>Listed by type and member, not by file, so a second opener in a listed file — another class's
    /// <c>Handle</c> too — is a new entry. The list is exact both ways.</para>
    /// <para>A <c>using static</c> or an alias of <c>DataScope</c>, under which <c>Tenant(id)</c> needs no type, is
    /// already refused by <see cref="Only_the_listed_files_open_a_platform_scope"/>.</para>
    /// </remarks>
    [Fact]
    public void Every_tenant_scope_opener_names_where_its_tenant_comes_from()
    {
        var sources = Sources();
        Assert.NotEmpty(sources);

        var opening = sources
            .SelectMany(source => TenantScopes(source.File, source.Text))
            .Select(found => found.Opener)
            .ToHashSet();

        var unlisted = opening.Except(TenantScopeOpeners.Keys).Order(StringComparer.Ordinal).ToList();
        var gone = TenantScopeOpeners.Keys.Except(opening).Order(StringComparer.Ordinal).ToList();
        Assert.True(
            unlisted.Count == 0 && gone.Count == 0,
            "Tenant scopes opened by a member not in TenantScopeOpeners (list each with where its tenant comes from):\n"
                + string.Join("\n", unlisted.Select(opener => $"  {opener}"))
                + "\nListed members that no longer open one:\n"
                + string.Join("\n", gone.Select(opener => $"  {opener}"))
        );
    }

    /// <summary>
    /// The guards parse each source with no preprocessor symbols, so code behind an <c>#if</c> the build takes would be
    /// disabled text to them, and a lift or a platform scope there would pass unseen. Production code branches on no
    /// symbol, then.
    /// </summary>
    /// <remarks>
    /// The PayFlex client is the one exception: <c>dotnet-svcutil</c> generates it, regenerating it would put the branch
    /// back, and it holds a SOAP proxy, no data access.
    /// </remarks>
    [Fact]
    public void Production_code_has_no_preprocessor_branches()
    {
        var sources = Sources();
        Assert.NotEmpty(sources);

        var offenders = sources
            .Where(source => source.File != GeneratedPayFlexClient)
            .SelectMany(source => Branches(source.File, source.Text))
            .ToList();

        Assert.True(offenders.Count == 0, Describe("an #if or #elif", offenders));
    }

    /// <summary>
    /// The guards above catch a lift, a platform scope and a tenant's scope however they are written, and nothing that
    /// only names them.
    /// </summary>
    [Fact]
    public void The_guards_read_syntax_not_spelling()
    {
        const string file = "Application/Sample.cs";

        Assert.Equal([9, 10, 11, 13, 15, 17, 18], StrayLifts(file, Evasions).Select(found => found.Line));
        Assert.Equal([9, 13, 15, 17, 18], UnnamedLifts(file, Evasions).Select(found => found.Line));
        Assert.Equal([19, 20], PlatformScopes(file, Evasions).Select(found => found.Line));
        Assert.Equal([1, 2, 3, 11, 13], PlatformScopes(file, PlatformEvasions).Select(found => found.Line));
        Assert.Equal(
            [
                (9, $"{file}: Sample.Open"),
                (10, $"{file}: Sample.Open"),
                (12, $"{file}: Sample.Open"),
                (13, $"{file}: Sample.Open"),
                (14, $"{file}: Sample.Open"),
                (19, $"{file}: Sample.Kind"),
                (26, $"{file}: Other.Open"),
                (27, $"{file}: Other.Open"),
            ],
            TenantScopes(file, TenantEvasions).Select(found => (found.Line, found.Opener))
        );
        Assert.Equal(
            [2, 4],
            Branches(file, "class A {}\n#if DEBUG\nclass B {}\n#elif RELEASE\n#endif\n").Select(found => found.Line)
        );
    }

    /// <summary>
    /// The ways to name the platform's scope without <c>DataScope.Platform</c>: a <c>using static</c> or an alias of either
    /// type (lines 1-3; a bare <c>Platform</c> under one cannot be told from any other name, so the directive itself
    /// counts), and the kind it is made of (lines 11, 13). Neither a plain namespace import nor a tenant's scope
    /// counts.
    /// </summary>
    private const string PlatformEvasions = """
        using static KuyumSmart.Application.Common.Tenancy.DataScope;
        using static KuyumSmart.Application.Common.Tenancy.DataScopeKind;
        using S = KuyumSmart.Application.Common.Tenancy.DataScope;
        using KuyumSmart.Application.Common.Tenancy;

        class Sample
        {
            void Set(DataScopeHolder holder)
            {
                holder.SetOnce(Platform);
                holder.SetOnce(new DataScope(DataScopeKind.Platform, null));
                holder.SetOnce(S.Platform);
                var kind = DataScopeKind.Platform;
                holder.SetOnce(DataScope.Tenant(7));
            }
        }
        """;

    /// <summary>
    /// The ways to open, set or name a tenant's scope: the runner by either overload, split across lines and as a
    /// method group, the factory, the kind it is made of, the holder's setter, the principal's scope and a service
    /// handed a tenant — each counted in the type and member it sits in (lines 9, 10, 12-14, 19, 26 and 27), so a
    /// second <c>Open</c> in another class is its own entry. A comment, a string and a tenant's id that is no scope
    /// count for nothing.
    /// </summary>
    private const string TenantEvasions = """
        using KuyumSmart.Application.Common.Tenancy;

        class Sample
        {
            // scopes.InTenantAsync(7, work) and DataScope.Tenant(7), in a comment
            void Open(IDataScopeRunner scopes, DataScopeHolder holder, Request request)
            {
                var text = "scopes.InTenantAsync(request.TenantId, work)";
                scopes.InTenantAsync(request.TenantId, _ => Task.CompletedTask);
                scopes.InTenantAsync<int>(
                    request.TenantId, _ => Task.FromResult(1));
                Func<int, Func<IServiceProvider, Task>, Task> group = scopes.InTenantAsync;
                holder.SetOnce(DataScope.Tenant(request.TenantId));
                holder.SetOnce(new DataScope(DataScopeKind.Tenant, request.TenantId));
                var id = request.Scope.TenantId;
            }

            bool Kind(DataScope scope) =>
                scope.Kind == DataScopeKind.Tenant;
        }

        class Other
        {
            Task Open(DataScopeHolder holder, ClaimsPrincipal user, ISubscriptionStatusService status, int tenant)
            {
                holder.SetOnce(PrincipalScope.Of(user));
                return status.GetStatusAsync(tenant);
            }
        }
        """;

    /// <summary>One of each way round the guards, and two mentions that are no call at all (lines 21 and 22).</summary>
    private const string Evasions = """
        using static Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions;
        using static KuyumSmart.Application.Common.QueryFilters;

        class Sample
        {
            void Read(IQueryable<Product> set, string key, DataScopeHolder holder, IDataScopeRunner scopes)
            {
                var url = "https://example.com/a//b";
                var staticCall = EntityFrameworkQueryableExtensions.IgnoreQueryFilters(set);
                var aliased = set.IgnoreQueryFilters([Tenant]);
                var variable = set.IgnoreQueryFilters([key]);
                var split = set
                    .IgnoreQueryFilters(
                    );
                var afterUrl = "https://x"; var unnamed = set.IgnoreQueryFilters();
                var named = set.WithDeleted();
                var bare = IgnoreQueryFilters(set);
                Func<IQueryable<Product>, IQueryable<Product>> group = EntityFrameworkQueryableExtensions.IgnoreQueryFilters;
                holder.SetOnce(DataScope.Platform);
                scopes.InPlatformAsync(_ => Task.CompletedTask);
                // set.IgnoreQueryFilters() and DataScope.Platform, in a comment
                var text = "set.IgnoreQueryFilters() and scopes.InPlatformAsync(work)";
            }
        }
        """;

    /// <summary>The files that may open a platform scope, each with why it is no tenant's request.</summary>
    private static readonly Dictionary<string, string> PlatformScopeOpeners = new()
    {
        ["Application/Common/Tenancy/DataScope.cs"] = "Defines the platform scope.",
        ["Infrastructure/Tenancy/DataScopeRunner.cs"] = "Defines InPlatformAsync, the one way work opens one.",
        ["Infrastructure/Tenancy/PrincipalScope.cs"] =
            "Gives a SuperAdmin's own principal, one with no tenant, the platform's scope: its request's and its "
            + "cookie re-check's; a tenant user's is its tenant.",
        ["Infrastructure/Identity/IdentityDirectory.cs"] =
            "The named platform lookups a tenant request may make (spec §8.6): the e-mail check, the impersonator.",
        ["Infrastructure/Services/ExchangeRates/ExchangeRateService.cs"] =
            "Loads the platform's rates into the copy every caller shares: a load no request owns, which nothing of "
            + "the request steers and which returns rates alone.",
        ["Infrastructure/Identity/SessionVersionStampValidator.cs"] =
            "Re-checks a SuperAdmin's own cookie, a principal with no tenant; "
            + "a tenant user's is re-checked in its tenant.",
        ["Infrastructure/Data/Seeders/DatabaseSeeder.cs"] = "Seeds at startup, before any request.",
        ["Infrastructure/Services/Background/AiStudioRenderJob.cs"] =
            "Hangfire: reads the render's tenant off its row, then runs the render in that tenant.",
        ["Infrastructure/Services/Background/AiStudioJobSweeper.cs"] =
            "Background service: re-delivers every tenant's stranded renders.",
        ["Infrastructure/Services/Background/CreditExpirySweeper.cs"] =
            "Hangfire: expires every tenant's lapsed credit lots.",
        ["Infrastructure/Services/Background/FreezeListRefreshJob.cs"] =
            "Hangfire: refreshes the platform's list, then rescans each tenant's open accounts in that tenant.",
        ["Infrastructure/Services/Background/InvoiceAutoIssueJob.cs"] =
            "Hangfire dispatcher: lists the tenants with invoicing work; each turn runs in its tenant.",
        ["Infrastructure/Services/Background/OrderTrackingSyncJob.cs"] =
            "Hangfire dispatcher: lists the tenants whose orders it syncs; each turn runs in its tenant.",
        ["Infrastructure/Services/Background/QrScanAutoCancelService.cs"] =
            "Background service: cancels every tenant's stale QR scans.",
        ["Infrastructure/Services/ExchangeRates/RateFeedWatcher.cs"] =
            "Background service: watches the platform's rate feed.",
        ["Infrastructure/Services/ExchangeRates/DevExchangeRateFeedService.cs"] =
            "Background service, Development only: feeds the platform's rates.",
        ["Infrastructure/Services/Telemetry/BusinessMetricsService.cs"] =
            "Background service: counts across every tenant.",
    };

    /// <summary>
    /// The members that open a tenant's scope, set one, name one or hand a tenant to a service that opens one, each
    /// with where its tenant comes from: a claim of the cookie the server signed, a row the work already holds, a
    /// tenant a SuperAdmin's request names, or — on the two anonymous ShortCode routes — the tenant a caller-supplied
    /// ShortCode decodes to. A ShortCode is obfuscation, not a secret (Sqids, no key): anyone with the source can make one for
    /// any piece. That path reads the one piece; the scan then meets the public-visibility gate, the image endpoint
    /// has none.
    /// </summary>
    private static readonly Dictionary<string, string> TenantScopeOpeners = new()
    {
        ["Application/Common/Tenancy/DataScope.cs: DataScope.Tenant"] = "Defines the tenant scope.",
        ["Application/Common/Tenancy/DataScope.cs: DataScope.IsTenant"] =
            "Asks whether a scope is a tenant's; opens none.",
        ["Infrastructure/Tenancy/DataScopeRunner.cs: DataScopeRunner.InTenantAsync"] =
            "Defines InTenantAsync; its callers below name the tenant.",
        ["Infrastructure/Tenancy/DataScopeRunner.cs: DataScopeRunner.Open"] =
            "Sets the child scope InTenantAsync or InPlatformAsync was handed.",
        ["Infrastructure/Tenancy/PrincipalScope.cs: PrincipalScope.Of"] =
            "The principal's tenant claim, in the cookie the server signed; an impersonation carries the target's.",
        ["Api/Middleware/DataScopeMiddleware.cs: DataScopeMiddleware.InvokeAsync"] =
            "The request's principal (PrincipalScope), set once for the request.",
        ["Infrastructure/Identity/SessionVersionStampValidator.cs: SessionVersionStampValidator.VerifySecurityStamp"] =
            "The checked cookie's own tenant claim (PrincipalScope), to find that cookie's account.",
        ["Infrastructure/Identity/IdentityDirectory.cs: IdentityDirectory.IncrementSessionVersionAsync"] =
            "The account's own row, which the login or the impersonation's exit has just found.",
        ["Application/Compliance/FreezeList/OpenRelationshipRescan.cs: OpenRelationshipRescan.CatchUpAsync"] =
            "Hangfire, in the platform scope: each card's own row, listed across tenants.",
        ["Application/Products/ScanProduct/ScanProductQuery.cs: ScanProductQueryHandler.LookupByShortCodeAsync"] =
            "The tenant a caller-supplied ShortCode decodes to (obfuscation, not a secret): that one piece is read, "
            + "and a stranger's scan then meets the public-visibility gate.",
        ["Application/Products/GetProductImage/GetProductImageQuery.cs: GetProductImageQueryHandler.Handle"] =
            "The tenant a caller-supplied ShortCode decodes to (obfuscation, not a secret): that one piece's photo "
            + "key; the image endpoint has no visibility gate.",
        ["Infrastructure/Services/AiStudio/CreditWalletService.cs: CreditWalletService.WithContextAsync"] =
            "The wallet's tenant, which its callers below hand it.",
        ["Application/AiStudio/Studio/Create/CreateAiStudioJobCommand.cs: CreateAiStudioJobCommandHandler.Handle"] =
            "ITenantScoped: the caller's tenant claim.",
        [
            "Application/AiStudio/Studio/Edit/CreateAiStudioEditJobCommand.cs: "
                + "CreateAiStudioEditJobCommandHandler.Handle"
        ] = "ITenantScoped: the caller's tenant claim.",
        [
            "Application/AiStudio/Studio/Upscale/CreateAiStudioUpscaleJobCommand.cs: "
                + "CreateAiStudioUpscaleJobCommandHandler.Handle"
        ] = "ITenantScoped: the caller's tenant claim.",
        ["Application/AiStudio/Credits/GetBalance/GetCreditBalanceQuery.cs: GetCreditBalanceQueryHandler.Handle"] =
            "The route's tenant only for a SuperAdmin; anyone else gets their own claim, or AccessDenied.",
        ["Infrastructure/Services/Background/AiStudioJobRunner.cs: AiStudioJobRunner.ChargeAndStartRenderingAsync"] =
            "The render's job row.",
        ["Infrastructure/Services/Background/AiStudioJobRunner.cs: AiStudioJobRunner.RenderAsync"] =
            "The render's job row.",
        ["Infrastructure/Services/Background/AiStudioJobRunner.cs: AiStudioJobRunner.FailFreshAsync"] =
            "The failing render's job row, read afresh.",
        ["Infrastructure/Services/Background/AiStudioJobRunner.cs: AiStudioJobRunner.FailJobAsync"] =
            "The failing render's job row.",
        ["Infrastructure/Services/Background/AiStudioRenderJob.cs: AiStudioRenderJob.RunAsync"] =
            "Hangfire: the render's job row, read across tenants in the platform scope.",
        ["Infrastructure/Services/Background/InvoiceAutoIssueJob.cs: InvoiceAutoIssueJob.RunTenantAsync"] =
            "Hangfire turn: a tenant its dispatcher listed in the platform scope.",
        ["Application/Marketplace/Invoicing/AutoIssue/InvoiceAutoIssueRun.cs: InvoiceAutoIssueRun.RunAsync"] =
            "The turn's tenant (InvoiceAutoIssueJob.RunTenantAsync).",
        ["Infrastructure/Services/Background/OrderTrackingSyncJob.cs: OrderTrackingSyncJob.RunTenantAsync"] =
            "Hangfire turn: a tenant its dispatcher listed, or the claim of an owner's ITenantScoped sync-now.",
        ["Application/OrderTracking/Sync/OrderTrackingSync.cs: OrderTrackingSync.MayRunAsync"] =
            "A tenant the dispatcher listed, or the turn's own.",
        [
            "Infrastructure/Services/Subscriptions/CachedSubscriptionStatusService.cs: "
                + "CachedSubscriptionStatusService.GetStatusAsync"
        ] = "The tenant its callers below ask about; it returns a status, no rows.",
        ["Api/Middleware/SubscriptionStatusMiddleware.cs: SubscriptionStatusMiddleware.InvokeAsync"] =
            "The caller's tenant claim.",
        ["Api/Common/ModuleGateEndpointFilter.cs: ModuleGateEndpointFilter.InvokeAsync"] = "The caller's tenant claim.",
        ["Application/Users/GetProfile/GetUserProfileQuery.cs: GetUserProfileQueryHandler.GetEnabledModulesAsync"] =
            "The signed-in account's own row.",
        ["Application/PriceScreens/Common/PriceScreenSheet.cs: PriceScreenSheet.IsPausedAsync"] =
            "The board's data scope: the paired TV's tenant claim, or the signed-in person's.",
        ["Application/TenantInvoicing/Common/TenantInvoicingService.cs: TenantInvoicingService.SellingWaysAsync"] =
            "The tenant a SuperAdmin's request names (SuperAdminPolicy, /api/tenants/{tenantId}/invoicing).",
        ["Api/Common/PriceScreenStream.cs: PriceScreenStream.TouchAsync"] =
            "The stream's Source: the paired TV's tenant claim.",
        ["Api/Common/PriceScreenStream.cs: PriceScreenStream.AskInTenantAsync"] =
            "The stream's Source: the paired TV's tenant claim, or the signed-in person's.",
        ["Api/Endpoints/PriceScreens.cs: PriceScreens.GetPriceScreen"] = "The paired TV's tenant claim.",
    };

    /// <summary>Where filters are lifted, and the one filter each place lifts.</summary>
    private static readonly Dictionary<string, string> LiftHomes = new()
    {
        ["Application/Common/Extensions/TenancyQueryExtensions.cs"] = "Tenant",
        ["Application/Common/Extensions/QueryableExtensions.cs"] = "SoftDelete",
    };

    /// <summary>
    /// Every reference to <c>IgnoreQueryFilters</c> outside <see cref="LiftHomes"/>, and every one inside them that does
    /// not lift exactly the filter its file owns, named as the constant.
    /// </summary>
    private static IEnumerable<(string File, int Line)> StrayLifts(string file, string source)
    {
        var tree = CSharpSyntaxTree.ParseText(source);
        foreach (var name in References(tree, "IgnoreQueryFilters"))
        {
            if (
                LiftHomes.TryGetValue(file, out var owned)
                && name.Parent is MemberAccessExpressionSyntax { Parent: InvocationExpressionSyntax call }
                && LiftsExactly(call, owned)
            )
                continue;

            yield return (file, LineOf(tree, name));
        }
    }

    /// <summary>Every reference to <c>IgnoreQueryFilters</c> that does not say which filters it lifts.</summary>
    private static IEnumerable<(string File, int Line)> UnnamedLifts(string file, string source)
    {
        var tree = CSharpSyntaxTree.ParseText(source);
        foreach (var name in References(tree, "IgnoreQueryFilters"))
        {
            if (Callee(name) is not { } call || call.ArgumentList.Arguments.Count < ArgumentsWhenNamed(name))
                yield return (file, LineOf(tree, name));
        }
    }

    /// <summary>
    /// Every place the source opens a platform scope or names the platform's: <c>InPlatformAsync</c>,
    /// <c>DataScope.Platform</c> or <c>DataScopeKind.Platform</c>, and any <c>using static</c> or alias of either type,
    /// under which the platform's scope can be named without its type.
    /// </summary>
    private static IEnumerable<(string File, int Line)> PlatformScopes(string file, string source)
    {
        var tree = CSharpSyntaxTree.ParseText(source);
        var root = tree.GetRoot();
        var opened = References(tree, "InPlatformAsync").Select(name => LineOf(tree, name));
        var named = root.DescendantNodes()
            .OfType<MemberAccessExpressionSyntax>()
            .Where(access => access.Name.Identifier.Text == "Platform" && IsScopeType(access.Expression))
            .Select(access => LineOf(tree, access));
        var imported = root.DescendantNodes()
            .OfType<UsingDirectiveSyntax>()
            .Where(directive =>
                (directive.StaticKeyword != default || directive.Alias is not null)
                && directive.NamespaceOrType is { } type
                && IsScopeType(type)
            )
            .Select(directive => LineOf(tree, directive));
        return opened.Concat(named).Concat(imported).Distinct().Order().Select(line => (file, line));
    }

    private static bool IsScopeType(ExpressionSyntax expression) =>
        RightmostName(expression) is "DataScope" or "DataScopeKind";

    /// <summary>
    /// The services that take a tenant as an <c>int</c> and read that tenant's rows in its own scope: a caller of one
    /// hands it a tenant as surely as a caller of <c>InTenantAsync</c> does. The credit wallet
    /// (<c>IAiStudioCreditService</c>) and the subscription status (<c>ISubscriptionStatusService</c>).
    /// </summary>
    private static readonly string[] TenantParameterEntryPoints =
    [
        "ConsumeAsync",
        "RefundConsumedAsync",
        "GetBalanceAsync",
        "EnsureSufficientBalanceAsync",
        "GetStatusAsync",
    ];

    /// <summary>
    /// Every place the source opens a tenant's scope, sets one or names one — <c>InTenantAsync</c>, a caller of
    /// <see cref="TenantParameterEntryPoints"/>, <c>DataScopeHolder.SetOnce</c>, <c>PrincipalScope.Of</c>,
    /// <c>DataScope.Tenant</c> or <c>DataScopeKind.Tenant</c> — with the member it sits in, as
    /// <c>file: Type.Member</c>.
    /// </summary>
    /// <remarks>
    /// <c>DataScope</c> has no public constructor and no settable part, so neither <c>new</c> nor <c>with</c> makes a
    /// tenant's scope outside its factory; reflection is not guarded.
    /// </remarks>
    private static IEnumerable<(int Line, string Opener)> TenantScopes(string file, string source)
    {
        var tree = CSharpSyntaxTree.ParseText(source);
        var opened = new[] { "InTenantAsync", "SetOnce" }
            .Concat(TenantParameterEntryPoints)
            .SelectMany(member => References(tree, member))
            .Cast<SyntaxNode>();
        var named = tree.GetRoot()
            .DescendantNodes()
            .OfType<MemberAccessExpressionSyntax>()
            .Where(access =>
                (access.Name.Identifier.Text == "Tenant" && IsScopeType(access.Expression))
                || (access.Name.Identifier.Text == "Of" && RightmostName(access.Expression) == "PrincipalScope")
            );
        return opened
            .Concat(named)
            .Select(node => (Line: LineOf(tree, node), Opener: $"{file}: {MemberOf(node)}"))
            .Distinct()
            .OrderBy(found => found.Line);
    }

    /// <summary>
    /// The method, property, field or constructor <paramref name="node"/> sits in, with the type that holds it:
    /// <c>Type.Member</c>, so two handlers' <c>Handle</c> in one file are two entries.
    /// </summary>
    /// <remarks>A lambda or a local function counts as the member that holds it.</remarks>
    private static string MemberOf(SyntaxNode node)
    {
        var member = node.Ancestors().OfType<MemberDeclarationSyntax>().FirstOrDefault();
        var name = member switch
        {
            MethodDeclarationSyntax method => method.Identifier.Text,
            PropertyDeclarationSyntax property => property.Identifier.Text,
            ConstructorDeclarationSyntax constructor => constructor.Identifier.Text,
            BaseFieldDeclarationSyntax field => field.Declaration.Variables[0].Identifier.Text,
            BaseTypeDeclarationSyntax type => type.Identifier.Text,
            _ => "(top level)",
        };
        var holder = node.Ancestors().OfType<BaseTypeDeclarationSyntax>().FirstOrDefault();
        return member is BaseTypeDeclarationSyntax || holder is null ? name : $"{holder.Identifier.Text}.{name}";
    }

    /// <summary>Every <c>#if</c> and <c>#elif</c> in the source.</summary>
    private static IEnumerable<(string File, int Line)> Branches(string file, string source)
    {
        var tree = CSharpSyntaxTree.ParseText(source);
        return tree.GetRoot()
            .DescendantTrivia()
            .Where(trivia =>
                trivia.IsKind(SyntaxKind.IfDirectiveTrivia) || trivia.IsKind(SyntaxKind.ElifDirectiveTrivia)
            )
            .Select(trivia => (file, tree.GetLineSpan(trivia.Span).StartLinePosition.Line + 1));
    }

    /// <summary>The PayFlex SOAP client, generated by <c>dotnet-svcutil</c>.</summary>
    private const string GeneratedPayFlexClient = "Infrastructure/Services/Invoicing/PayFlex/Generated/Reference.cs";

    /// <summary>The names in code — invoked, or passed as a method group — that refer to <paramref name="member"/>.</summary>
    /// <remarks>Comments are trivia and strings are literals, so neither holds a name.</remarks>
    private static IEnumerable<SimpleNameSyntax> References(SyntaxTree tree, string member) =>
        tree.GetRoot().DescendantNodes().OfType<SimpleNameSyntax>().Where(name => name.Identifier.Text == member);

    /// <summary>The call <paramref name="name"/> is the callee of, or null when it is a method group.</summary>
    private static InvocationExpressionSyntax? Callee(SimpleNameSyntax name) =>
        name.Parent switch
        {
            InvocationExpressionSyntax call when call.Expression == name => call,
            MemberAccessExpressionSyntax access when access.Name == name => access.Parent as InvocationExpressionSyntax,
            MemberBindingExpressionSyntax binding => binding.Parent as InvocationExpressionSyntax,
            _ => null,
        };

    /// <summary>
    /// How many arguments a call of <paramref name="name"/> has once it names its filters: the filters alone as an
    /// extension call, the source and the filters as a static one — through the class, or bare under a
    /// <c>using static</c>.
    /// </summary>
    private static int ArgumentsWhenNamed(SimpleNameSyntax name) =>
        name.Parent switch
        {
            MemberAccessExpressionSyntax access
                when RightmostName(access.Expression) == "EntityFrameworkQueryableExtensions" => 2,
            MemberAccessExpressionSyntax or MemberBindingExpressionSyntax => 1,
            _ => 2,
        };

    /// <summary>Whether <paramref name="call"/> lifts <paramref name="filter"/> and nothing else, named as the constant.</summary>
    private static bool LiftsExactly(InvocationExpressionSyntax call, string filter) =>
        call.ArgumentList.Arguments is [{ Expression: var keys }]
        && ElementsOf(keys) is [MemberAccessExpressionSyntax key]
        && key.Name.Identifier.Text == filter
        && RightmostName(key.Expression) == "QueryFilters";

    /// <summary>The keys a filter list holds; a spread or anything else unreadable stands as null, so it never matches.</summary>
    private static ExpressionSyntax?[] ElementsOf(ExpressionSyntax keys) =>
        keys switch
        {
            CollectionExpressionSyntax collection =>
            [
                .. collection.Elements.Select(element => (element as ExpressionElementSyntax)?.Expression),
            ],
            ImplicitArrayCreationExpressionSyntax array => [.. array.Initializer.Expressions],
            ArrayCreationExpressionSyntax { Initializer: { } initializer } => [.. initializer.Expressions],
            _ => [],
        };

    /// <summary><c>DataScope</c> for <c>DataScope</c> and for <c>KuyumSmart.Application.Common.Tenancy.DataScope</c>.</summary>
    private static string? RightmostName(ExpressionSyntax expression) =>
        expression switch
        {
            SimpleNameSyntax name => name.Identifier.Text,
            MemberAccessExpressionSyntax access => access.Name.Identifier.Text,
            AliasQualifiedNameSyntax alias => alias.Name.Identifier.Text,
            QualifiedNameSyntax qualified => qualified.Right.Identifier.Text,
            _ => null,
        };

    private static int LineOf(SyntaxTree tree, SyntaxNode node) =>
        tree.GetLineSpan(node.Span).StartLinePosition.Line + 1;

    /// <summary>Every production source, by its path under <c>src/backend</c>.</summary>
    private static List<(string File, string Text)> Sources() => [.. ReadSources()];

    private static IEnumerable<(string File, string Text)> ReadSources()
    {
        var backend = Path.Combine(RepositoryRoot.Path, "src", "backend");
        foreach (var project in ProductionProjects)
        {
            foreach (
                var path in Directory.EnumerateFiles(
                    Path.Combine(backend, project),
                    "*.cs",
                    SearchOption.AllDirectories
                )
            )
            {
                var file = Path.GetRelativePath(backend, path).Replace('\\', '/');
                if (file.Split('/').Any(segment => segment is "bin" or "obj"))
                    continue;

                yield return (file, File.ReadAllText(path));
            }
        }
    }

    private static string Describe(string what, IReadOnlyCollection<(string File, int Line)> offenders) =>
        $"Production code with {what}:\n" + string.Join("\n", offenders.Select(o => $"  {o.File}:{o.Line}"));
}
