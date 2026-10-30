using KuyumSmart.Application.Compliance.Common;
using KuyumSmart.Domain.Compliance;

namespace KuyumSmart.Tests.TestSupport;

/// <summary>A screening that answers what the test set and remembers who asked.</summary>
internal sealed class FakeScreening : IComplianceScreening
{
    public bool Hold { get; init; }

    public List<(int CounterpartyId, ScreeningTrigger Trigger)> Calls { get; } = [];

    public static FakeScreening Passing() => new();

    public static FakeScreening Holding() => new() { Hold = true };

    public Task<bool> ScreenAsync(int counterpartyId, ScreeningTrigger trigger, CancellationToken cancellationToken)
    {
        Calls.Add((counterpartyId, trigger));
        return Task.FromResult(Hold);
    }
}
