using KuyumSmart.Application.Compliance.Common;
using KuyumSmart.Domain.Compliance;

namespace KuyumSmart.Tests.TestSupport;

/// <summary>A screening that answers what the test set and remembers who asked.</summary>
internal sealed class FakeScreening : IComplianceScreening
{
    public bool Hold { get; init; }

    public List<(int TenantId, int CounterpartyId, ScreeningTrigger Trigger)> Calls { get; } = [];

    public static FakeScreening Passing() => new();

    public static FakeScreening Holding() => new() { Hold = true };

    public Task<ScreeningVerdict> ScreenAsync(
        int tenantId,
        int counterpartyId,
        ScreeningTrigger trigger,
        CancellationToken cancellationToken
    )
    {
        Calls.Add((tenantId, counterpartyId, trigger));
        return Task.FromResult(new ScreeningVerdict(Hold));
    }
}
