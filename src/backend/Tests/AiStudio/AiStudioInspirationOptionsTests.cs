using KuyumSmart.Application.Common.Options;

namespace KuyumSmart.Tests.AiStudio;

public class AiStudioInspirationOptionsTests
{
    /// <summary>
    /// The gallery publishes each tile's SOURCE photograph, so promotion is gated on the asset belonging to the
    /// showcase tenant. Unconfigured must therefore mean "nobody", not "anybody": a default of 1 (or of any id)
    /// would make a forgotten config line the one path that publishes a stranger's raw product photo to their
    /// competitors, which is the entire failure this option exists to remove.
    /// <para>The value ships in <c>appsettings.json</c>; this test guards the fallback when it is absent.</para>
    /// </summary>
    [Fact]
    public void ShowcaseTenant_DefaultsToNone_SoAnUnconfiguredDeploymentPublishesNothing()
    {
        Assert.Null(new AiStudioInspirationOptions().ShowcaseTenantId);
    }
}
