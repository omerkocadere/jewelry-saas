using KuyumSmart.Application.AiStudio.Studio.Rendering;

namespace KuyumSmart.Tests.AiStudio;

public class CreativeScenePlanTests
{
    [Fact]
    public void RoundTrips_ThroughJson()
    {
        var plan = new CreativeScenePlan("intimate premium gifting", "open velvet case",
            "close and product-dominant", "warm restrained glow", "deep green with warm gold", "minimal, one prop");
        var back = CreativeScenePlan.FromJson(plan.ToJson());
        Assert.Equal(plan, back);
    }

    [Fact]
    public void FromJson_ReturnsNull_OnGarbage() => Assert.Null(CreativeScenePlan.FromJson("{ not json"));

    [Fact]
    public void ArrayFromJson_ParsesFour() =>
        Assert.Equal(4, CreativeScenePlan.ArrayFromJson(
            """[{"concept":"a","surface":"b","composition":"c","lighting":"d","colorRelation":"e","propApproach":"f"},{"concept":"a","surface":"b","composition":"c","lighting":"d","colorRelation":"e","propApproach":"f"},{"concept":"a","surface":"b","composition":"c","lighting":"d","colorRelation":"e","propApproach":"f"},{"concept":"a","surface":"b","composition":"c","lighting":"d","colorRelation":"e","propApproach":"f"}]""")!.Length);
}
