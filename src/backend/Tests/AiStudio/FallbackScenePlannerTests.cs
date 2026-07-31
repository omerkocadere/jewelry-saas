using KuyumSmart.Application.Common.Interfaces.AiStudio;
using KuyumSmart.Domain.AiStudio.Studio;
using KuyumSmart.Infrastructure.Services.AiStudio;

namespace KuyumSmart.Tests.AiStudio;

public class FallbackScenePlannerTests
{
    private static CreativeSetRequest Req(int count) => AiStudioTestData.SetRequest(count);

    [Fact]
    public void Plan_ReturnsRequestedCount_AllDistinctCompositions()
    {
        var plans = FallbackScenePlanner.Plan(Req(4));
        Assert.Equal(4, plans.Length);
        Assert.Equal(4, plans.Select(p => p.Composition).Distinct().Count());
    }
}
