using System.ComponentModel.DataAnnotations;
using KuyumSmart.Application.Common.Options;

namespace KuyumSmart.Tests.Common;

/// <summary>
/// The device-key gate is enforced by an Api-layer endpoint filter, which this project cannot reference.
/// What is testable here is the startup guard: a missing key would 401 every handheld in the field, so
/// the app must refuse to start rather than fail the whole fleet at runtime.
/// </summary>
public class DeviceAuthOptionsTests
{
    private static List<ValidationResult> Validate(DeviceAuthOptions options)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(options, new ValidationContext(options), results, validateAllProperties: true);
        return results;
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void MissingKey_FailsStartup(string key)
    {
        var results = Validate(new DeviceAuthOptions { Key = key });

        Assert.Contains(results, r => r.MemberNames.Contains(nameof(DeviceAuthOptions.Key)));
    }

    [Fact]
    public void UnsetKey_FailsStartup()
    {
        var results = Validate(new DeviceAuthOptions());

        Assert.Contains(results, r => r.MemberNames.Contains(nameof(DeviceAuthOptions.Key)));
    }

    [Fact]
    public void ConfiguredKey_Passes()
    {
        var results = Validate(new DeviceAuthOptions { Key = "k7Qp2mZx9vRt4Nw8sLj3Hy6Bd5Fg1Cn0" });

        Assert.Empty(results);
    }
}
