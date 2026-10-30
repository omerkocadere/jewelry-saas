using KuyumSmart.Application.Valuables.Common;

namespace KuyumSmart.Tests.Valuables;

/// <summary>The version the margin cache keys on.</summary>
public class TenantRatesVersionTests
{
    [Fact]
    public void ASave_MovesOnlyItsOwnTenantsVersion()
    {
        var versions = new TenantRatesVersion();
        var (ours, theirs) = (versions.For(1), versions.For(2));

        versions.Advance(1);

        Assert.NotEqual(ours, versions.For(1));
        Assert.Equal(theirs, versions.For(2));
    }

    /// <summary>
    /// A restarted process counting from zero again would build the keys the last one wrote — and a
    /// distributed cache would hand back the margins from before the tenant's last save as current.
    /// </summary>
    [Fact]
    public void ARestartedProcess_DoesNotStartWhereTheLastOneDid()
    {
        var before = new TenantRatesVersion();
        before.Advance(1);

        var after = new TenantRatesVersion();

        Assert.NotEqual(before.For(1), after.For(1));
        Assert.NotEqual(new TenantRatesVersion().For(1), after.For(1));
    }
}
