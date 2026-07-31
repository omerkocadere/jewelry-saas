using KuyumSmart.Domain.AiStudio.Studio;

namespace KuyumSmart.Tests.AiStudio;

public class AngleBudgetTests
{
    [Fact]
    public void For_StrictlyAlternates_AnchorFirst()
    {
        // The lead render (index 0) — and every single-variation job — is always the faithful anchor, so the
        // primary result is never a fidelity-risking re-angle; a re-angle only ever lands on an odd slot, so it
        // never claims the lead nor more than half the set.
        Assert.Equal(
            [AngleFreedom.SourceClose, AngleFreedom.Subtle, AngleFreedom.SourceClose, AngleFreedom.Subtle],
            Enumerable.Range(0, 4).Select(AngleBudget.For)
        );
    }
}
