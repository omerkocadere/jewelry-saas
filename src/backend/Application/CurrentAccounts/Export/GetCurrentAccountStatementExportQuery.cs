using KuyumSmart.Application.Common.Helpers;
using KuyumSmart.Application.CurrentAccounts.Common;
using KuyumSmart.Domain.CurrentAccounts;
using KuyumSmart.Domain.Valuables;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Application.CurrentAccounts.Export;

/// <summary>
/// The cari ekstre as a spreadsheet — the file a customer takes to their accountant, or the shop
/// mails when someone disputes a balance.
/// </summary>
/// <remarks>
/// <para>Carries the opening balance (devir) as its first row and the closing balance as its last.
/// Without them the sheet is a list of movements that proves nothing: <c>devir + Σborç − Σalacak =
/// bakiye</c> is the only line that lets the reader check the page by hand, and dropping either end
/// leaves the arithmetic open.</para>
/// </remarks>
public sealed record GetCurrentAccountStatementExportQuery(
    int CounterpartyId,
    SettlementUnit Unit,
    DateTimeOffset From,
    DateTimeOffset To
) : IQuery<byte[]>, ITenantScoped;

internal sealed class GetCurrentAccountStatementExportQueryHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    ILocalizer localizer,
    [FromKeyedServices(ExportFormat.Excel)] IExportBuilder excelBuilder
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

        // The two balance rows are rows, not a header block: a spreadsheet the reader will sort or
        // filter loses a floating header, and then the closing figure belongs to nothing.
        List<StatementExportRow> rows =
        [
            StatementExportRow.Balance(request.From, localizer["Export.OpeningBalance"], statement.OpeningBalance),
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
            StatementExportRow.Balance(request.To, localizer["Export.ClosingBalance"], statement.ClosingBalance),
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
