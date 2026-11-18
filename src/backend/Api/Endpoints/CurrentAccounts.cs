using System.Globalization;
using KuyumSmart.Application.CurrentAccounts.Common;
using KuyumSmart.Application.CurrentAccounts.Export;
using KuyumSmart.Application.CurrentAccounts.GetBalances;
using KuyumSmart.Application.CurrentAccounts.GetBalanceTotals;
using KuyumSmart.Application.CurrentAccounts.GetCreditStanding;
using KuyumSmart.Application.CurrentAccounts.GetEntries;
using KuyumSmart.Application.CurrentAccounts.PostEntry;
using KuyumSmart.Application.CurrentAccounts.SetCreditLimit;

namespace KuyumSmart.Api.Endpoints;

public sealed class CurrentAccounts : IEndpointGroup
{
    public static void Map(RouteGroupBuilder groupBuilder)
    {
        // Reading a balance is part of serving a customer: a seller has to see what someone owes
        // before the goods leave the counter.
        var reads = groupBuilder.MapGroup(string.Empty).RequireAuthorization(SecurityExtensions.AnyTenantRolePolicy);

        // Money taken or paid against a debt is the counter's work, so any tenant role posts it. The
        // supervised half of the same endpoint — opening balances, corrections and anything in has
        // grams — is refused to the counter by the handler, which is the only place that sees which
        // kind was sent.
        var counter = groupBuilder.MapGroup(string.Empty).RequireAuthorization(SecurityExtensions.AnyTenantRolePolicy);

        // Setting how much a customer may owe is a risk decision, not a counter one.
        var admin = groupBuilder.MapGroup(string.Empty).RequireAuthorization(SecurityExtensions.TenantAdminPolicy);

        reads
            .MapGet(GetBalances, "balances")
            .Produces<PaginatedList<CounterpartyBalanceRowDto>>(StatusCodes.Status200OK);

        // What the list adds up to, under the list's own filter.
        reads
            .MapGet(GetBalanceTotals, "balances/totals")
            .Produces<IReadOnlyList<CurrentAccountBalanceTotalDto>>(StatusCodes.Status200OK);

        reads
            .MapGet(GetEntries, "{counterpartyId:int}/entries")
            .Produces<PaginatedList<CurrentAccountEntryDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound);

        // No 404 on this one: a customer with no account owes nothing, which is an answer the
        // counter can use. See GetCounterpartyCreditStandingQueryHandler.
        reads
            .MapGet(GetCreditStanding, "{counterpartyId:int}/credit-standing")
            .Produces<CounterpartyCreditStandingDto>(StatusCodes.Status200OK);

        // The ledger tab's period and register, as the file the customer is handed. A read, so the same
        // policy: the customer asking for their ekstre is standing at the counter, not waiting for an admin.
        reads
            .MapGet(ExportStatement, "{counterpartyId:int}/statement/export")
            // Xlsx, not OctetStream: this endpoint has no Format param, so the concrete type is the
            // honest one. Exactly one, either way — see docs/API-CLIENT.md.
            .Produces<Stream>(StatusCodes.Status200OK, ExportContentTypes.Xlsx)
            .ProducesProblem(StatusCodes.Status404NotFound);

        counter
            .MapPost(PostEntry, "{counterpartyId:int}/entries")
            .Produces<int>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        admin
            .MapPut(SetCreditLimit, "{counterpartyId:int}/credit-limit")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    /// <summary>Who owes the tenant, with each debt aged</summary>
    internal static async Task<IResult> GetBalances([AsParameters] GetCurrentAccountBalancesQuery query, ISender sender)
    {
        var result = await sender.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>What the balance list adds up to: owed and owing, per unit</summary>
    internal static async Task<IResult> GetBalanceTotals(
        [AsParameters] GetCurrentAccountBalanceTotalsQuery query,
        ISender sender
    )
    {
        var result = await sender.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>One customer's ledger movements</summary>
    internal static async Task<IResult> GetEntries([AsParameters] GetCurrentAccountEntriesQuery query, ISender sender)
    {
        var result = await sender.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>One customer's risk position: credit limit and open balances</summary>
    internal static async Task<IResult> GetCreditStanding(
        [AsParameters] GetCounterpartyCreditStandingQuery query,
        ISender sender
    )
    {
        var result = await sender.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Account statement (cari ekstre) for one settlement unit, as a spreadsheet</summary>
    /// <remarks>
    /// Either end of the period may be left out: the sheet then starts at the account's first movement, or runs to its
    /// last. It closes with the closing balance, and opens with the balance carried in (devir) when it has a start.
    /// </remarks>
    internal static async Task<IResult> ExportStatement(
        [AsParameters] GetCurrentAccountStatementExportQuery query,
        ISender sender
    )
    {
        var result = await sender.Send(query);

        // Named for the period that was asked for: an open end has no day to print. Written the one way
        // every culture reads and no file system refuses — the request's own culture would print 10/11/2026.
        string[] days =
        [
            .. new[] { query.From, query.To }
                .OfType<DateTimeOffset>()
                .Select(day => DateOnly.FromDateTime(day.Date).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
        ];
        var period = days.Length == 0 ? string.Empty : $"-{string.Join('_', days)}";

        return result.Match(
            bytes => Results.File(bytes, ExportContentTypes.Xlsx, $"statement-{query.CounterpartyId}{period}.xlsx"),
            CustomResults.Problem
        );
    }

    /// <summary>Post a collection, payment, correction or opening balance</summary>
    internal static async Task<IResult> PostEntry(
        int counterpartyId,
        PostCurrentAccountEntryCommand command,
        ISender sender
    )
    {
        var result = await sender.Send(command with { CounterpartyId = counterpartyId });

        return result.Match(
            id => Results.Created($"/api/CurrentAccounts/{counterpartyId}/entries/{id}", id),
            CustomResults.Problem
        );
    }

    /// <summary>Set or clear a customer's risk limit</summary>
    internal static async Task<IResult> SetCreditLimit(
        int counterpartyId,
        SetCreditLimitCommand command,
        ISender sender
    )
    {
        var result = await sender.Send(command with { CounterpartyId = counterpartyId });
        return result.Match(Results.NoContent, CustomResults.Problem);
    }
}
