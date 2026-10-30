using FluentValidation.TestHelper;
using KuyumSmart.Application.Common.Extensions;
using KuyumSmart.Application.Common.Helpers;
using KuyumSmart.Application.CurrentAccounts.Common;
using KuyumSmart.Application.CurrentAccounts.Export;
using KuyumSmart.Domain.Counterparties;
using KuyumSmart.Domain.CurrentAccounts;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.CurrentAccounts;

/// <summary>
/// The period of a cari ekstre: either end may be left open, and an open end is the books' own — never a
/// date somebody had to make up.
/// </summary>
/// <remarks>
/// <para>The bug this pins: the export wanted both ends, so a screen with no start picked sent 1 January
/// 2000 — and the sheet the customer was handed opened with a devir row dated 01.01.2000.</para>
///
/// <para><b>Against a real server</b>: the opening balance is a SUM and the period two WHERE clauses, and
/// "the last day is on the page" is what SQL returns for a movement posted at 14:00 on it.</para>
///
/// <para>A tenant of its own. Mehmet Demir's lira account: ₺10.000 owed from before the books were kept
/// here (1 September), ₺5.000 bought on account (15 September), ₺3.000 paid at 14:00 on 30 September.
/// ₺12.000 owed.</para>
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class StatementPeriodTests(SqlServerFixture fixture) : IAsyncLifetime
{
    /// <summary>The tenants this test seeded, removed when it ends.</summary>
    /// <remarks>
    /// Each test seeds a tenant of its own, so nothing here clashes with a neighbour — but a card left
    /// behind holds its account, and a neighbour that clears cards across tenants then trips the account's
    /// restricting foreign key. What this class writes, it takes away.
    /// </remarks>
    private readonly List<Seeded> _seeded = [];

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        foreach (var tenant in _seeded)
        {
            await using var db = fixture.CreateContext(tenant.Owner);

            var accountIds = await db
                .CurrentAccounts.Where(a => a.CounterpartyId == tenant.CounterpartyId)
                .Select(a => a.Id)
                .ToListAsync();

            await db.CurrentAccountEntries.Where(e => accountIds.Contains(e.CurrentAccountId)).ExecuteDeleteAsync();
            await db.CurrentAccountBalances.Where(b => accountIds.Contains(b.CurrentAccountId)).ExecuteDeleteAsync();
            await db.CurrentAccounts.Where(a => accountIds.Contains(a.Id)).ExecuteDeleteAsync();
            await db.Counterparties.WithDeleted().Where(c => c.Id == tenant.CounterpartyId).ExecuteDeleteAsync();
        }
    }

    private static readonly DateTimeOffset September1 = new(2026, 9, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset September15 = new(2026, 9, 15, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset September30At14 = new(2026, 9, 30, 14, 0, 0, TimeSpan.Zero);

    /// <summary>The 30th as a date box sends it: its midnight.</summary>
    private static readonly DateTimeOffset September30 = new(2026, 9, 30, 0, 0, 0, TimeSpan.Zero);

    /// <summary>When the file is made.</summary>
    private static readonly DateTimeOffset Now = new(2026, 10, 10, 11, 30, 0, TimeSpan.Zero);

    private sealed record Seeded(FakeCurrentUser Owner, int CounterpartyId);

    /// <summary>What the sheet was built from, in the column order the handler declares.</summary>
    private sealed class RecordingExport : IExportBuilder
    {
        public List<object?[]> Rows { get; } = [];

        public byte[] Build<T>(IEnumerable<T> rows, (string Header, Func<T, object?> Selector)[] columns)
        {
            Rows.AddRange(rows.Select(row => columns.Select(column => column.Selector(row)).ToArray()));
            return [];
        }
    }

    private const int Date = 0;
    private const int Label = 1;
    private const int RunningBalance = 6;

    private async Task<Seeded> SeedAsync()
    {
        int tenantId;
        await using (var db = fixture.CreateContext())
        {
            var tenant = new Tenant { Name = $"Tenant {Guid.NewGuid():N}"[..20] };
            db.Tenants.Add(tenant);
            await db.SaveChangesAsync();
            tenantId = tenant.Id;
        }

        var owner = FakeCurrentUser.OnTenant(tenantId);
        await using var own = fixture.CreateContext(owner);

        var card = new Counterparty
        {
            TenantId = tenantId,
            FullName = "Mehmet Demir",
            Type = CounterpartyType.Individual,
        };
        own.Counterparties.Add(card);
        await own.SaveChangesAsync();

        var account = CurrentAccount.Open(card.Id);
        account.TenantId = tenantId;
        own.CurrentAccounts.Add(account);
        await own.SaveChangesAsync();

        own.CurrentAccountEntries.AddRange(
            Entry(
                account.Id,
                tenantId,
                CurrentAccountEntryType.OpeningBalance,
                10_000m,
                September1,
                LedgerDirection.Debit
            ),
            Entry(account.Id, tenantId, CurrentAccountEntryType.Sale, 5_000m, September15),
            Entry(account.Id, tenantId, CurrentAccountEntryType.Collection, 3_000m, September30At14)
        );
        await own.SaveChangesAsync();

        var seeded = new Seeded(owner, card.Id);
        _seeded.Add(seeded);
        return seeded;
    }

    private static CurrentAccountEntry Entry(
        int accountId,
        int tenantId,
        CurrentAccountEntryType type,
        decimal amount,
        DateTimeOffset at,
        LedgerDirection? direction = null
    )
    {
        var entry = CurrentAccountEntry.Create(
            accountId,
            SettlementUnit.TRY,
            amount,
            type,
            new CurrentAccountEntryContext(at, ActorId: null, "Ayşe"),
            direction
        );
        entry.TenantId = tenantId;
        return entry;
    }

    private async Task<Statement> LoadAsync(Seeded tenant, DateTimeOffset? from, DateTimeOffset? to)
    {
        await using var db = fixture.CreateContext(tenant.Owner);

        var loaded = await StatementLoader.LoadAsync(
            db,
            tenant.Owner,
            tenant.CounterpartyId,
            SettlementUnit.TRY,
            from,
            to,
            CancellationToken.None
        );

        Assert.True(loaded.IsSuccess, loaded.IsFailure ? loaded.Error.Code : null);
        return loaded.Value.Statement;
    }

    private async Task<List<object?[]>> SheetAsync(Seeded tenant, DateTimeOffset? from, DateTimeOffset? to)
    {
        await using var db = fixture.CreateContext(tenant.Owner);
        var sheet = new RecordingExport();

        var built = await new GetCurrentAccountStatementExportQueryHandler(
            db,
            tenant.Owner,
            new FakeLocalizer(),
            sheet,
            new FixedTimeProvider(Now)
        ).Handle(
            new GetCurrentAccountStatementExportQuery(tenant.CounterpartyId, SettlementUnit.TRY, from, to),
            CancellationToken.None
        );

        Assert.True(built.IsSuccess, built.IsFailure ? built.Error.Code : null);
        return sheet.Rows;
    }

    [RequiresDockerFact]
    public async Task WithNoPeriod_TheStatementIsTheWholeLedger_AndOpensFromZero()
    {
        var tenant = await SeedAsync();

        var statement = await LoadAsync(tenant, from: null, to: null);

        Assert.Equal(0m, statement.OpeningBalance);
        Assert.Equal([10_000m, 15_000m, 12_000m], statement.Lines.Select(l => l.RunningBalance));
        Assert.Equal(12_000m, statement.ClosingBalance);
    }

    [RequiresDockerFact]
    public async Task WithAStartOnly_WhatCameBeforeIsCarriedIn_AndThePageRunsToTheLastMovement()
    {
        var tenant = await SeedAsync();

        var statement = await LoadAsync(tenant, from: September15.AddDays(-5), to: null);

        Assert.Equal(10_000m, statement.OpeningBalance);
        Assert.Equal([15_000m, 12_000m], statement.Lines.Select(l => l.RunningBalance));
        Assert.Equal(12_000m, statement.ClosingBalance);
    }

    [RequiresDockerFact]
    public async Task WithAnEndOnly_ThePageStartsAtTheFirstMovement_AndItsLastDayIsOnIt()
    {
        var tenant = await SeedAsync();

        // The date box sends the 30th's midnight; what was paid at 14:00 that day belongs on the page.
        var throughThe30th = await LoadAsync(tenant, from: null, to: September30);
        Assert.Equal(0m, throughThe30th.OpeningBalance);
        Assert.Equal(12_000m, throughThe30th.ClosingBalance);

        var throughThe29th = await LoadAsync(tenant, from: null, to: September30.AddDays(-1));
        Assert.Equal([10_000m, 15_000m], throughThe29th.Lines.Select(l => l.RunningBalance));
        Assert.Equal(15_000m, throughThe29th.ClosingBalance);
    }

    [RequiresDockerFact]
    public async Task ASheetWithNoStart_HasNoDevirRow_AndClosesWhereTheBooksStandAsItIsMade()
    {
        var tenant = await SeedAsync();

        var rows = await SheetAsync(tenant, from: null, to: null);

        // Three movements and the closing balance: nothing was carried in from before the first of them,
        // so no row says so — and no row carries a date nobody picked.
        Assert.Equal(4, rows.Count);
        Assert.DoesNotContain(rows, row => (string?)row[Label] == "Export.OpeningBalance");
        Assert.Equal(September1, rows[0][Date]);
        Assert.Equal(10_000m, rows[0][RunningBalance]);

        Assert.Equal("Export.ClosingBalance", rows[^1][Label]);
        Assert.Equal(Now, rows[^1][Date]);
        Assert.Equal(12_000m, rows[^1][RunningBalance]);
    }

    [RequiresDockerFact]
    public async Task ASheetWithAPeriod_OpensWithTheDevirOfItsFirstDay_AndClosesOnItsLast()
    {
        var tenant = await SeedAsync();
        var from = September15.AddDays(-5);

        var rows = await SheetAsync(tenant, from, to: September30);

        Assert.Equal(4, rows.Count);
        Assert.Equal("Export.OpeningBalance", rows[0][Label]);
        Assert.Equal(from, rows[0][Date]);
        Assert.Equal(10_000m, rows[0][RunningBalance]);

        Assert.Equal("Export.ClosingBalance", rows[^1][Label]);
        Assert.Equal(September30, rows[^1][Date]);
        Assert.Equal(12_000m, rows[^1][RunningBalance]);
    }

    private static readonly GetCurrentAccountStatementExportQueryValidator Validator = new(new FakeLocalizer());

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void APeriod_MayBeLeftOpenAtEitherEnd(bool withStart, bool withEnd)
    {
        var query = new GetCurrentAccountStatementExportQuery(
            CounterpartyId: 7,
            SettlementUnit.TRY,
            withStart ? September1 : null,
            withEnd ? September30 : null
        );

        Validator.TestValidate(query).ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public void ABackwardsPeriod_IsRefused()
    {
        var query = new GetCurrentAccountStatementExportQuery(7, SettlementUnit.TRY, September30, September1);

        Validator.TestValidate(query).ShouldHaveValidationErrorFor(x => x.To);
    }
}
