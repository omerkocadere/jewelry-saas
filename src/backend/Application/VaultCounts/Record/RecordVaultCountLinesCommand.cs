using KuyumSmart.Application.VaultCounts.Common;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.VaultCounts.Record;

/// <param name="CountedQuantity">
/// What was found. <c>null</c> clears the line back to uncounted — a seller who typed into the wrong
/// row needs a way back that is not "type the expected figure", which would silently agree with the
/// book instead of leaving the line alone.
/// </param>
public sealed record VaultCountEntry(int LineId, decimal? CountedQuantity);

/// <summary>
/// Writes what was found onto one or more lines of an open sheet.
/// </summary>
/// <remarks>
/// A batch rather than a call per row: at the counter a seller counts the cash drawer in one go and
/// then looks up, and a request per keystroke turns a shaky connection into a half-recorded sheet.
/// Nothing here touches a drawer balance — a count changes nothing until it is closed.
/// </remarks>
public sealed record RecordVaultCountLinesCommand(int CountId, IReadOnlyList<VaultCountEntry> Entries)
    : ICommand,
        ITenantScoped;

internal sealed class RecordVaultCountLinesCommandHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : ICommandHandler<RecordVaultCountLinesCommand>
{
    public async Task<Result> Handle(RecordVaultCountLinesCommand request, CancellationToken cancellationToken)
    {
        var countResult = await VaultCountAccess.FindOpenAsync(context, currentUser, request.CountId, cancellationToken);
        if (countResult.IsFailure)
            return Result.Failure(countResult.Error);

        var count = countResult.Value;
        var byId = count.Lines.ToDictionary(l => l.Id);

        // Every line is resolved before any is written: a batch that half-applied would leave the
        // seller's screen and the sheet disagreeing about rows they can no longer see.
        if (request.Entries.FirstOrDefault(e => !byId.ContainsKey(e.LineId)) is { } unknown)
            return Result.Failure(VaultCountErrors.LineNotFound(unknown.LineId));

        foreach (var entry in request.Entries)
            byId[entry.LineId].Record(entry.CountedQuantity);

        await context.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
