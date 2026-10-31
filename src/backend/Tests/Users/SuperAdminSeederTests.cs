using KuyumSmart.Application.Common.Tenancy;
using KuyumSmart.Domain.Users;
using KuyumSmart.Infrastructure.Data.Seeders;
using KuyumSmart.Infrastructure.Identity;
using KuyumSmart.Tests.TestSupport;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Tests.Users;

/// <summary>
/// The SuperAdmin the configuration names is the one password the app sets from a file rather than a form, and it is
/// held to the same rule: one the login would refuse stops startup with a message that says which setting and why,
/// never what the password is, instead of seeding an account nobody could sign in to.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class SuperAdminSeederTests(SqlServerFixture fixture)
{
    private async Task SeedAsync(string email, string password)
    {
        await using var host = new IdentityHost(fixture);
        await using var request = host.Request(DataScope.Platform);
        // Startup seeds the roles first (DatabaseSeeder); the SuperAdmin is added to one.
        await RoleSeeder.SeedAsync(
            request.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<int>>>(),
            NullLogger.Instance
        );
        await SuperAdminSeeder.SeedAsync(
            request.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>(),
            Options.Create(new SuperAdminOptions { Email = email, Password = password }),
            NullLogger.Instance
        );
    }

    private async Task<bool> ExistsAsync(string email)
    {
        await using var db = fixture.CreateContext();
        return await db.Users.IgnoreQueryFilters().AnyAsync(u => u.Email == email);
    }

    private static string NewEmail() => $"sa{Guid.NewGuid():N}"[..16] + "@example.com";

    [RequiresDockerTheory]
    [InlineData(PasswordRules.MinLength - 1)]
    [InlineData(PasswordRules.MaxLength + 1)]
    public async Task A_configured_password_outside_the_rule_stops_startup_and_seeds_nobody(int length)
    {
        var email = NewEmail();
        var password = new string('q', length);

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => SeedAsync(email, password));

        Assert.Contains("SuperAdmin:Password", refused.Message, StringComparison.Ordinal);
        Assert.Contains($"{PasswordRules.MinLength} to {PasswordRules.MaxLength}", refused.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(password, refused.Message, StringComparison.Ordinal);
        Assert.False(await ExistsAsync(email));
    }

    [RequiresDockerFact]
    public async Task A_configured_password_within_the_rule_seeds_the_SuperAdmin()
    {
        var email = NewEmail();

        await SeedAsync(email, new string('q', PasswordRules.MaxLength));

        Assert.True(await ExistsAsync(email));
    }
}
