using System.ComponentModel.DataAnnotations;
using System.Reflection;
using KuyumSmart.Domain.AiStudio.Studio;
using KuyumSmart.Infrastructure.Services.AiStudio;
using KuyumSmart.Infrastructure.Services.Background;

namespace KuyumSmart.Tests.AiStudio;

/// <summary>
/// Pins the relationships the AI Studio staleness machinery depends on and that nothing else enforces.
/// <para>
/// Everything downstream reads these budgets as "this job is abandoned" — the sweeper re-delivers it, the runner
/// fails it (charging nothing when it never started, refunding when it did), and the active-job query stops
/// showing it. Set a budget beneath what a healthy job legitimately takes and all three misfire in the same
/// direction: the platform cancels and refunds work the jeweler is still waiting for. Nothing at runtime would
/// report that — the job simply "fails" for no visible reason.
/// </para>
/// The numbers are only defensible as a chain, so the chain is what is asserted rather than the values.
/// </summary>
public class AiStudioStalenessBudgetTests
{
    /// <summary>Everything a claimed job does around the provider wait: source prepare, the concurrent variation
    /// downloads and re-encodes, S3 uploads, asset rows. Generous on purpose — this failure is asymmetric, since
    /// cutting early destroys real work while cutting late costs only a little more spinner.</summary>
    private static readonly TimeSpan NonProviderOverhead = TimeSpan.FromMinutes(2);

    private static int MaxConfigurablePollTimeoutSeconds =>
        (int)
            typeof(ImageQueueOptions)
                .GetProperty(nameof(ImageQueueOptions.PollTimeoutSeconds), BindingFlags.Public | BindingFlags.Instance)!
                .GetCustomAttribute<RangeAttribute>()!
                .Maximum;

    private static TimeSpan SweepInterval =>
        (TimeSpan)
            typeof(AiStudioJobSweeper).GetField("SweepInterval", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(
                null
            )!;

    [Fact]
    public void StalledAfter_CoversTheSlowestConfigurableRender()
    {
        var slowestHealthyJob = TimeSpan.FromSeconds(MaxConfigurablePollTimeoutSeconds) + NonProviderOverhead;

        Assert.True(
            AiStudioJob.StalledAfter >= slowestHealthyJob,
            $"StalledAfter ({AiStudioJob.StalledAfter.TotalMinutes:F0} min) must cover the slowest healthy job "
                + $"({slowestHealthyJob.TotalMinutes:F0} min = {MaxConfigurablePollTimeoutSeconds}s max poll timeout "
                + $"+ {NonProviderOverhead.TotalMinutes:F0} min overhead). As written, a render that used its full "
                + "provider wait would be swept, failed and refunded while it was still working. Raise StalledAfter "
                + "or lower the Range ceiling on PollTimeoutSeconds."
        );
    }

    /// <summary>The two budgets measure different waits, and the whole reason for having two is that delivery is
    /// vastly faster than rendering. Collapsing them (or inverting them) silently reintroduces the problem they
    /// were split to solve: a job lost in its first second held on screen for a render's worth of time.</summary>
    [Fact]
    public void UnclaimedAfter_IsMuchTighterThanStalledAfter()
    {
        Assert.True(
            AiStudioJob.UnclaimedAfter < AiStudioJob.StalledAfter,
            $"UnclaimedAfter ({AiStudioJob.UnclaimedAfter.TotalMinutes:F0} min) must stay below StalledAfter "
                + $"({AiStudioJob.StalledAfter.TotalMinutes:F0} min): a Queued job waits only for a sub-second queue "
                + "pickup, so holding it to the render budget is exactly the delay the split exists to remove."
        );
    }

    /// <summary>Queue pickup is notification-driven and sub-second; a budget in minutes is already enormous
    /// relative to that. This is the floor that keeps a busy-queue moment from failing a healthy job.</summary>
    [Fact]
    public void UnclaimedAfter_LeavesRoomForAQueueThatIsMomentarilyBusy()
    {
        Assert.InRange(AiStudioJob.UnclaimedAfter, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(3));
    }

    /// <summary>A job surfaces at its budget plus up to one sweep interval, so a tick near the budget itself
    /// would roughly double the wait the budget exists to cap — which is how a tight bound quietly stops being
    /// tight. Measured against the SHORTEST budget, since that is the one under time pressure.</summary>
    [Fact]
    public void SweepInterval_DoesNotDominateTheTightestBudget()
    {
        Assert.True(
            SweepInterval <= AiStudioJob.UnclaimedAfter / 2,
            $"Sweep interval ({SweepInterval.TotalMinutes:F0} min) must be at most half of UnclaimedAfter "
                + $"({AiStudioJob.UnclaimedAfter.TotalMinutes:F0} min) so detection latency stays a small addition "
                + "to the budget rather than dominating it."
        );
    }

    /// <summary>
    /// One minute either side of each budget — enough to land clear of the boundary without drifting into the
    /// neighbouring budget's territory.
    /// </summary>
    private static readonly double Margin = 1.0;

    /// <summary>
    /// Ages are DERIVED from the budgets rather than written as literals. The rows used to be fixed at 1/3/6
    /// minutes, which straddled the boundaries only for the budgets in force the day they were typed: raising
    /// <see cref="AiStudioJob.StalledAfter"/> to 7 minutes left the "6 minutes is past budget" row simply wrong,
    /// and would have left the other rows quietly testing nothing at all had they not been asserted. Derived ages
    /// move with the budgets, so these cases keep testing the boundary instead of a remembered number.
    /// </summary>
    private static readonly (AiStudioJobStatus Status, double AgeMinutes, bool PastBudget)[] BoundaryCases =
    [
        // Queued waits only on delivery, so it is judged against the tight budget...
        (AiStudioJobStatus.Queued, AiStudioJob.UnclaimedAfter.TotalMinutes - Margin, false),
        (AiStudioJobStatus.Queued, AiStudioJob.UnclaimedAfter.TotalMinutes + Margin, true),
        // ...while a claimed job gets the full render budget.
        (AiStudioJobStatus.Rendering, AiStudioJob.StalledAfter.TotalMinutes - Margin, false),
        (AiStudioJobStatus.Rendering, AiStudioJob.StalledAfter.TotalMinutes + Margin, true),
        // And must NOT be cut at the tight one — this row is the regression that splitting the budgets fixed.
        (AiStudioJobStatus.Rendering, AiStudioJob.UnclaimedAfter.TotalMinutes + Margin, false),
    ];

    public static TheoryData<AiStudioJobStatus, double, bool> PastBudgetCases()
    {
        var data = new TheoryData<AiStudioJobStatus, double, bool>();
        foreach (var (status, ageMinutes, pastBudget) in BoundaryCases)
            data.Add(status, ageMinutes, pastBudget);
        return data;
    }

    public static TheoryData<AiStudioJobStatus, double> BoundaryAges()
    {
        var data = new TheoryData<AiStudioJobStatus, double>();
        foreach (var (status, ageMinutes, _) in BoundaryCases)
            data.Add(status, ageMinutes);
        return data;
    }

    [Theory]
    [MemberData(nameof(PastBudgetCases))]
    public void IsPastBudget_JudgesEachStatusAgainstWhatItIsActuallyWaitingOn(
        AiStudioJobStatus status,
        double ageMinutes,
        bool expectedPastBudget
    )
    {
        var now = new DateTimeOffset(2026, 8, 15, 12, 0, 0, TimeSpan.Zero);
        var job = new AiStudioJob { Status = status, Created = now - TimeSpan.FromMinutes(ageMinutes) };

        Assert.Equal(expectedPastBudget, job.IsPastBudget(now));
    }

    /// <summary>The sweeper hunts by the expression and the active-job query presents by its complement; if they
    /// ever disagreed, a job would be swept and failed while the screen still showed it as running.</summary>
    [Theory]
    [MemberData(nameof(BoundaryAges))]
    public void PastBudgetExpression_AgreesWithTheInstanceRuleAndItsOwnComplement(
        AiStudioJobStatus status,
        double ageMinutes
    )
    {
        var now = new DateTimeOffset(2026, 8, 15, 12, 0, 0, TimeSpan.Zero);
        var job = new AiStudioJob { Status = status, Created = now - TimeSpan.FromMinutes(ageMinutes) };

        var pastBudget = AiStudioJob.PastBudget(now).Compile()(job);
        var withinBudget = AiStudioJob.WithinBudget(now).Compile()(job);

        Assert.Equal(job.IsPastBudget(now), pastBudget);
        Assert.NotEqual(pastBudget, withinBudget);
    }

    /// <summary>
    /// The set an age-based sweep may cancel is exactly the two PRE-QUEUE states — and this test exists because
    /// getting it wrong is silent and expensive.
    /// <para>
    /// The sweep originally matched every non-terminal status. A render that legitimately ran past
    /// <see cref="AiStudioJob.StalledAfter"/> was therefore re-delivered, and the runner — which treated any
    /// non-Queued job as an interrupted one — failed and refunded it out from under the worker still producing
    /// it. Nothing was broken; the job was just slow. Age can only mean "stranded" while no worker can possibly
    /// hold the job, which is true of these two states and false of every other.
    /// </para>
    /// </summary>
    [Theory]
    [InlineData(AiStudioJobStatus.Queued, true)]
    [InlineData(AiStudioJobStatus.AwaitingSource, true)]
    [InlineData(AiStudioJobStatus.Validating, false)]
    [InlineData(AiStudioJobStatus.RemovingBackground, false)]
    [InlineData(AiStudioJobStatus.Rendering, false)]
    public void OnlyPreQueueStates_MayBeCancelledByAnAgeBasedSweep(AiStudioJobStatus status, bool expected) =>
        Assert.Equal(expected, new AiStudioJob { Status = status }.IsPreQueue);

    /// <summary>Every non-terminal status is accounted for above, so a status added later cannot quietly inherit
    /// "cancellable by age" — the default a bare enum member would otherwise get.</summary>
    [Fact]
    public void EveryNonTerminalStatus_IsClassifiedByThePreQueueRule()
    {
        AiStudioJobStatus[] classified =
        [
            AiStudioJobStatus.Queued,
            AiStudioJobStatus.AwaitingSource,
            AiStudioJobStatus.Validating,
            AiStudioJobStatus.RemovingBackground,
            AiStudioJobStatus.Rendering,
        ];

        var nonTerminal = Enum.GetValues<AiStudioJobStatus>()
            .Where(s => s is not (AiStudioJobStatus.Completed or AiStudioJobStatus.Failed))
            .Order()
            .ToArray();

        Assert.Equal(classified.Order().ToArray(), nonTerminal);
    }
}
