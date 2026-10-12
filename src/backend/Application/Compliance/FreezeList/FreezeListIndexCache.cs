namespace KuyumSmart.Application.Compliance.FreezeList;

/// <summary>The current list, indexed once per version and held for the process — a screening never reads 2.300 rows.</summary>
/// <remarks>
/// <para>Each call asks the database one cheap question, "which version is current"; only a new answer reloads the rows.
/// A refresh needs to tell nobody: the next screening sees the new version and rebuilds.</para>
/// <para>Singleton; the caller lends its own <see cref="IApplicationDbContext"/>.</para>
/// </remarks>
public sealed class FreezeListIndexCache
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private FreezeListIndex _current = FreezeListIndex.Empty;

    public async Task<FreezeListIndex> GetAsync(IApplicationDbContext context, CancellationToken cancellationToken)
    {
        var versionId = await CurrentVersionIdAsync(context, cancellationToken);
        if (versionId == _current.VersionId)
            return _current;

        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (versionId == _current.VersionId)
                return _current;

            var entries = await context.FreezeListEntries.AsNoTracking().ToListAsync(cancellationToken);
            _current = new FreezeListIndex(versionId, entries);
            return _current;
        }
        finally
        {
            _gate.Release();
        }
    }

    private static Task<int?> CurrentVersionIdAsync(
        IApplicationDbContext context,
        CancellationToken cancellationToken
    ) =>
        context
            .FreezeListVersions.OrderByDescending(v => v.Id)
            .Select(v => (int?)v.Id)
            .FirstOrDefaultAsync(cancellationToken);
}
