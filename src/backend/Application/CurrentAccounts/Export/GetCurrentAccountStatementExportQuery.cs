using KuyumSmart.Application.Common.Helpers;
using KuyumSmart.Application.CurrentAccounts.Common;
using KuyumSmart.Domain.CurrentAccounts;
using KuyumSmart.Domain.Valuables;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Application.CurrentAccounts.Export;

/// <summary>
/// The cari ekstre as a spreadsheet — the file a customer takes to their accountant, or the tenant
/// mails when someone disputes a balance.
/// </summary>
/// <param name="Unit">
/// One register per statement. A gram statement and a lira statement are two documents, and printing
/// one under the other's heading is how a customer is told they owe 12,000 lira instead of 12 grams.
/// </param>
/// <param name="From">The first day on the sheet. Left out, the sheet starts at the account's first movement.</param>
/// <param name="To">
/// The last day on the sheet, inclusive — a movement posted at 14:00 on it belongs on the page. Left out,
/// the sheet runs to the account's last movement.
/// </param>
/// <remarks>
/// <para>Carries the opening balance (devir) as its first row and the closing balance as its last.
/// Without them the sheet is a list of movements that proves nothing: <c>devir + Σborç − Σalacak =
/// bakiye</c> is the only line that lets the reader check the page by hand, and dropping either end
/// leaves the arithmetic open.</para>
///
/// <para><b>A sheet with no start has no devir row.</b> Devir is what the account carried in from before
/// the page, and before the account's first movement there is nothing: the arithmetic already closes from
/// zero — <c>Σborç − Σalacak = bakiye</c> — and a row reading "Devir 0,00" would need a date to stand on,
/// which is the date nobody has. The period is the server's to resolve for the same reason: a caller made
/// to send both ends invents the missing one, and the invented day was printed on the customer's paper.</para>
/// </remarks>
public sealed record GetCurrentAccountStatementExportQuery(
    int CounterpartyId,
    SettlementUnit Unit,
    DateTimeOffset? From,
    DateTimeOffset? To
) : IQuery<byte[]>, ITenantScoped;

internal sealed class GetCurrentAccountStatementExportQueryHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    ILocalizer localizer,
    [FromKeyedServices(ExportFormat.Excel)] IExportBuilder excelBuilder,
    TimeProvider timeProvider
) : IQueryHandler<GetCurrentAccountStatementExportQuery, byte[]>
{
    public async Task<Result<byte[]>> Handle(
        GetCurrentAccountStatementExportQuery request,
        CancellationToken cancellationToken
    )
    {
        var loaded = await StatementLoader.LoadAsync(
            context,
            currentUser,
            request.CounterpartyId,
            request.Unit,
            request.From,
            request.To,
            cancellationToken
        );

        if (loaded.IsFailure)
            return Result.Failure<byte[]>(loaded.Error);

        var statement = loaded.Value.Statement;

        // Devir is what came in from before the page — so only a page that has a "before".
        IEnumerable<StatementExportRow> opening = request.From is { } from
            ? [StatementExportRow.Balance(from, localizer["Export.OpeningBalance"], statement.OpeningBalance)]
            : [];

        // A sheet left open at the end closes where the books stand as it is made: that is the moment
        // its last figure is true at, and a real one.
        var closesAt = request.To ?? timeProvider.GetUtcNow();

        // The two balance rows are rows, not a header block: a spreadsheet the reader will sort or
        // filter loses a floating header, and then the closing figure belongs to nothing.
        List<StatementExportRow> rows =
        [
            .. opening,
            .. statement.Lines.Select(l => new StatementExportRow
            {
                OccurredAt = l.OccurredAt,
                EntryType = localizer[EntryTypeKey(l.EntryType)],
                Description = l.Description,
                ActorFullName = l.ActorFullName,
                // Zero prints blank: a ledger column shows a figure or nothing, and a page of 0,00 in
                // the column that does not apply is how the eye stops finding the one that does.
                Debit = l.Debit == 0m ? null : l.Debit,
                Credit = l.Credit == 0m ? null : l.Credit,
                RunningBalance = l.RunningBalance,
            }),
            StatementExportRow.Balance(closesAt, localizer["Export.ClosingBalance"], statement.ClosingBalance),
        ];

        return excelBuilder.Build(rows, BuildColumns(request.Unit));
    }

    private static string EntryTypeKey(CurrentAccountEntryType entryType) => $"Export.EntryType.{entryType}";

    private (string, Func<StatementExportRow, object?>)[] BuildColumns(SettlementUnit unit)
    {
        // The unit rides in the money headers rather than a column of its own: a statement is one
        // register throughout, so a repeated "gr" down every row says nothing the heading cannot.
        var suffix = $" ({localizer[$"Export.Unit.{unit}"]})";

        return
        [
            (localizer["Export.Date"], r => r.OccurredAt),
            (localizer["Export.EntryType"], r => r.EntryType),
            (localizer["Export.Description"], r => r.Description),
            (localizer["Export.Actor"], r => r.ActorFullName),
            (localizer["Export.Debit"] + suffix, r => r.Debit),
            (localizer["Export.Credit"] + suffix, r => r.Credit),
            (localizer["Export.RunningBalance"] + suffix, r => r.RunningBalance),
        ];
    }
}

internal sealed class StatementExportRow
{
    public DateTimeOffset OccurredAt { get; init; }
    public string EntryType { get; init; } = string.Empty;
    public string? Description { get; init; }
    public string? ActorFullName { get; init; }
    public decimal? Debit { get; init; }
    public decimal? Credit { get; init; }
    public decimal RunningBalance { get; init; }

    /// <summary>A devir or closing row — a balance with no movement behind it, so no borç/alacak.</summary>
    public static StatementExportRow Balance(DateTimeOffset at, string label, decimal balance) =>
        new()
        {
            OccurredAt = at,
            EntryType = label,
            RunningBalance = balance,
        };
}
