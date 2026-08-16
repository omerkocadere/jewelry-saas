using System.ComponentModel.DataAnnotations;
using KuyumSmart.Infrastructure.Services.AiStudio;

namespace KuyumSmart.Tests.AiStudio;

/// <summary>
/// <c>AiStudio:Planner:Provider</c> has no default, and this is the guard that keeps it that way.
/// <para>
/// The planner degrades silently by design — a client that cannot reach its vendor returns null and the render
/// continues on <c>FallbackScenePlanner</c>'s deterministic plans. That is right for a transient outage and
/// wrong for a misconfiguration: defaulting to a vendor whose key an environment never set produces no error,
/// no warning above Debug, and no failed render — only duller images on every job, forever. Startup is the last
/// place this is still visible, so a missing provider has to fail there.
/// </para>
/// </summary>
public class PlannerOptionsTests
{
    private static List<ValidationResult> Validate(PlannerOptions options)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(options, new ValidationContext(options), results, validateAllProperties: true);
        return results;
    }

    [Fact]
    public void UnsetProvider_FailsStartup()
    {
        var results = Validate(new PlannerOptions());

        Assert.Contains(results, r => r.MemberNames.Contains(nameof(PlannerOptions.Provider)));
    }

    [Theory]
    [InlineData(PlannerProvider.Anthropic)]
    [InlineData(PlannerProvider.OpenAi)]
    public void NamedProvider_Passes(PlannerProvider provider)
    {
        var results = Validate(new PlannerOptions { Provider = provider });

        Assert.Empty(results);
    }

    /// <summary>Every enum member must have a client wired in <c>AiStudioServiceExtensions</c>; the switch there
    /// throws rather than picking one. This is the reminder that adding a member is two edits, not one.</summary>
    [Fact]
    public void EveryProvider_IsOneOfTheTwoWiredClients()
    {
        Assert.Equal(
            [PlannerProvider.Anthropic, PlannerProvider.OpenAi],
            Enum.GetValues<PlannerProvider>().Order().ToArray()
        );
    }
}
