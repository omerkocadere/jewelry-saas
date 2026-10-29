using KuyumSmart.Application.Common.Interfaces;
using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.Common.Tenancy;
using KuyumSmart.Application.Users.GetAll;
using KuyumSmart.Application.Users.GetByTenant;
using KuyumSmart.Application.Users.ResetPassword;
using KuyumSmart.Application.Users.Search;
using KuyumSmart.Application.Users.Update;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Users;
using KuyumSmart.Infrastructure.Identity;
using KuyumSmart.Tests.TestSupport;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Tests.Users;

/// <summary>
/// A SuperAdmin's user screens read every shop's accounts, or the one shop they name, from the platform scope — the
/// scope whose own filter sees only platform accounts. Each test seeds two shops, so a read that leans on the filter,
/// or forgets the shop it names, shows.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class PlatformUserReadsTests(SqlServerFixture fixture)
{
    /// <summary>Every shop's matches, a leaver's included and marked: the seller filter has to be able to name them.</summary>
    [RequiresDockerFact]
    public async Task SearchUsers_lists_every_shop()
    {
        var term = $"Zq{Guid.NewGuid():N}"[..10];
        var shop = await ShopSeed.ShopAsync(fixture);
        var another = await ShopSeed.ShopAsync(fixture);
        var here = await IdentityHost.AccountAsync(fixture, shop, Roles.StoreStaff, term + "a");
        var there = await IdentityHost.AccountAsync(fixture, another, Roles.StoreStaff, term + "b", deleted: true);
        await using var host = new IdentityHost(fixture);
        await using var request = AsSuperAdmin(host);

        var found = await new SearchUsersQueryHandler(
            request.ServiceProvider.GetRequiredService<IApplicationDbContext>()
        ).Handle(new SearchUsersQuery(term), default);

        Assert.Equal(
            [(here.Id, false), (there.Id, true)],
            found.Value.Select(u => (u.Id, u.IsDeleted)).OrderBy(u => u.Id)
        );
    }

    [RequiresDockerFact]
    public async Task GetUsersByTenant_lists_the_named_shop_only()
    {
        var shop = await ShopSeed.ShopAsync(fixture);
        var another = await ShopSeed.ShopAsync(fixture);
        var first = await IdentityHost.AccountAsync(fixture, shop, Roles.TenantAdmin);
        var second = await IdentityHost.AccountAsync(fixture, shop, Roles.StoreStaff);
        await IdentityHost.AccountAsync(fixture, another, Roles.TenantAdmin);
        await using var host = new IdentityHost(fixture);
        await using var request = AsSuperAdmin(host);
        var services = request.ServiceProvider;

        var listed = await new GetUsersByTenantQueryHandler(
            services.GetRequiredService<IUserManager>(),
            services.GetRequiredService<ICurrentUser>(),
            services.GetRequiredService<IApplicationDbContext>()
        ).Handle(new GetUsersByTenantQuery(shop), default);

        Assert.Equal([first.Id, second.Id], listed.Value.Select(u => u.Id).Order());
        Assert.Equal([Roles.TenantAdmin], listed.Value.Single(u => u.Id == first.Id).Roles);
    }

    /// <summary>
    /// The guard counts the admins of the target's shop and no other: one of two may step down, the last may not,
    /// though another shop still has an admin of its own.
    /// </summary>
    [RequiresDockerFact]
    public async Task Last_admin_guard_counts_the_named_shops_admins()
    {
        var shop = await ShopSeed.ShopAsync(fixture);
        var another = await ShopSeed.ShopAsync(fixture);
        var first = await IdentityHost.AccountAsync(fixture, shop, Roles.TenantAdmin);
        var last = await IdentityHost.AccountAsync(fixture, shop, Roles.TenantAdmin);
        await IdentityHost.AccountAsync(fixture, another, Roles.TenantAdmin);
        await using var host = new IdentityHost(fixture);

        var steppedDown = await DemoteAsync(host, first);
        var refused = await DemoteAsync(host, last);

        Assert.True(steppedDown.IsSuccess, steppedDown.IsFailure ? steppedDown.Error.Code : null);
        Assert.Equal(UserErrors.CannotDemoteLastAdmin, refused.Error);
    }

    [RequiresDockerFact]
    public async Task SuperAdmin_can_reset_a_shop_users_password()
    {
        var shop = await ShopSeed.ShopAsync(fixture);
        var account = await IdentityHost.AccountAsync(fixture, shop, Roles.StoreStaff);
        await using var host = new IdentityHost(fixture);
        await using var request = AsSuperAdmin(host);
        var services = request.ServiceProvider;

        var reset = await new ResetUserPasswordCommandHandler(
            services.GetRequiredService<IUserManager>(),
            services.GetRequiredService<ICurrentUser>()
        ).Handle(new ResetUserPasswordCommand(account.Id.ToString(), "new-secret-9"), default);

        Assert.True(reset.IsSuccess, reset.IsFailure ? reset.Error.Code : null);
        var stored = await IdentityHost.StoredAsync(fixture, account.Id);
        Assert.NotEqual(
            PasswordVerificationResult.Failed,
            new PasswordHasher<ApplicationUser>().VerifyHashedPassword(stored, stored.PasswordHash!, "new-secret-9")
        );
    }

    [RequiresDockerFact]
    public async Task GetAllUsers_lists_every_shop()
    {
        var shop = await ShopSeed.ShopAsync(fixture);
        var another = await ShopSeed.ShopAsync(fixture);
        var here = await IdentityHost.AccountAsync(fixture, shop, Roles.TenantAdmin);
        var there = await IdentityHost.AccountAsync(fixture, another, Roles.StoreStaff);
        await using var host = new IdentityHost(fixture);
        await using var request = AsSuperAdmin(host);
        var services = request.ServiceProvider;
        var handler = new GetAllUsersQueryHandler(
            services.GetRequiredService<IUserManager>(),
            services.GetRequiredService<ICurrentUser>(),
            services.GetRequiredService<IApplicationDbContext>()
        );

        var listed = new List<int>();
        foreach (var email in new[] { here.Email!, there.Email! })
            listed.AddRange(
                (await handler.Handle(new GetAllUsersQuery { Email = email }, default)).Value.Items.Select(u => u.Id)
            );

        Assert.Equal([here.Id, there.Id], listed);
    }

    /// <summary>The platform dashboard and the shop list count each shop's accounts.</summary>
    [RequiresDockerFact]
    public async Task User_statistics_count_every_shop()
    {
        var shop = await ShopSeed.ShopAsync(fixture);
        var another = await ShopSeed.ShopAsync(fixture);
        await IdentityHost.AccountAsync(fixture, shop, Roles.TenantAdmin);
        await IdentityHost.AccountAsync(fixture, shop, Roles.StoreStaff);
        await IdentityHost.AccountAsync(fixture, another, Roles.TenantAdmin);
        await using var host = new IdentityHost(fixture);
        await using var request = AsSuperAdmin(host);

        var counts = await request
            .ServiceProvider.GetRequiredService<IUserStatisticsService>()
            .GetUserCountsByTenantsAsync([shop, another]);

        Assert.Equal(2, counts[shop]);
        Assert.Equal(1, counts[another]);
    }

    /// <summary>A SuperAdmin's request, as <c>DataScopeMiddleware</c> scopes it: the platform.</summary>
    private static AsyncServiceScope AsSuperAdmin(IdentityHost host) =>
        host.Request(DataScope.Platform, IdentityHost.SessionOf(SuperAdmin, Roles.SuperAdmin));

    /// <summary>A SuperAdmin with no shop. Never stored: nothing here reads the SuperAdmin's own account.</summary>
    private static readonly ApplicationUser SuperAdmin = new()
    {
        Id = int.MaxValue,
        UserName = "platform@example.com",
        SecurityStamp = "stamp",
    };

    /// <summary>The SuperAdmin's user form, saved with the account unchanged but for a role below admin.</summary>
    private static async Task<Result> DemoteAsync(IdentityHost host, ApplicationUser admin)
    {
        await using var request = AsSuperAdmin(host);
        var services = request.ServiceProvider;
        return await new UpdateUserCommandHandler(
            services.GetRequiredService<IUserManager>(),
            services.GetRequiredService<ICurrentUser>()
        ).Handle(
            new UpdateUserCommand(
                admin.Id.ToString(),
                admin.FirstName,
                admin.LastName,
                admin.PhoneNumber,
                admin.Email!,
                Roles.StoreStaff,
                null
            ),
            default
        );
    }
}
