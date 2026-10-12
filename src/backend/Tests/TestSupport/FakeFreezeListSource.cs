using KuyumSmart.Application.Compliance.FreezeList;

namespace KuyumSmart.Tests.TestSupport;

/// <summary>A freeze-list source that answers what the test set, or fails the way the test asked.</summary>
internal sealed class FakeFreezeListSource : IFreezeListSource
{
    public int Calls { get; private set; }

    public IReadOnlyList<FreezeListRecord> Answer { get; set; } = [];

    public Exception? Fail { get; set; }

    public Task<IReadOnlyList<FreezeListRecord>> FetchAsync(CancellationToken cancellationToken)
    {
        Calls++;
        return Fail is { } failure
            ? Task.FromException<IReadOnlyList<FreezeListRecord>>(failure)
            : Task.FromResult(Answer);
    }

    public static FreezeListRecord Row(
        int number,
        string name,
        string? identity = null,
        string sanction = "İç Dondurma"
    ) => new(number, name, identity, null, null, sanction, null, null, null, null, null, null, null);

    /// <summary>A list of <paramref name="count"/> rows, numbered from 1, with distinct names.</summary>
    public static IReadOnlyList<FreezeListRecord> List(int count) =>
        [.. Enumerable.Range(1, count).Select(i => Row(i, $"KISI {i} SOYAD"))];
}
