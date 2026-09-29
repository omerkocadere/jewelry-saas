using KuyumSmart.Application.Common.Interfaces.Storage;
using KuyumSmart.Application.Tenants.Logo;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.PriceScreens;

/// <summary>An admin sets, replaces and removes the shop's logo.</summary>
[Collection(SqlServerCollection.Name)]
public class TenantLogoCommandsTests(SqlServerFixture fixture)
{
    private readonly RecordingLogos _logos = new();

    [RequiresDockerFact]
    public async Task Uploading_SetsTheShopsLogo_AndAnswersWithItsUrl()
    {
        var shop = await SeedAsync(logoKey: null);

        var result = await UploadAsync(shop);

        Assert.Equal("signed:logo-1", result.Value);
        Assert.Equal("logo-1", await LogoKeyAsync(shop));
    }

    [RequiresDockerFact]
    public async Task ANewLogo_ReplacesTheOld_AndTheOldIsDeleted()
    {
        var shop = await SeedAsync(logoKey: "logo-old");

        await UploadAsync(shop);

        Assert.Equal("logo-1", await LogoKeyAsync(shop));
        Assert.Equal(["logo-old"], _logos.Deleted);
    }

    [RequiresDockerFact]
    public async Task ARefusedImage_LeavesTheOldLogoWhereItWas()
    {
        var shop = await SeedAsync(logoKey: "logo-old");
        _logos.Refuse = true;

        var result = await UploadAsync(shop);

        Assert.True(result.IsFailure);
        Assert.Equal("logo-old", await LogoKeyAsync(shop));
        Assert.Empty(_logos.Deleted);
    }

    [RequiresDockerFact]
    public async Task Removing_ClearsTheLogo_AndDeletesIt()
    {
        var shop = await SeedAsync(logoKey: "logo-old");

        await using (var db = fixture.CreateContext(FakeCurrentUser.OnTenant(shop)))
            Assert.True(
                (await new RemoveTenantLogoCommandHandler(db, _logos, FakeCurrentUser.OnTenant(shop)).Handle(new RemoveTenantLogoCommand(), default)).IsSuccess
            );

        Assert.Null(await LogoKeyAsync(shop));
        Assert.Equal(["logo-old"], _logos.Deleted);
    }

    private async Task<Result<string>> UploadAsync(int shop)
    {
        var user = FakeCurrentUser.OnTenant(shop);
        await using var db = fixture.CreateContext(user);
        return await new UploadTenantLogoCommandHandler(db, _logos, new PrefixUrlSigner(), user).Handle(
            new UploadTenantLogoCommand(new MemoryStream([1, 2, 3])),
            CancellationToken.None
        );
    }

    private async Task<string?> LogoKeyAsync(int shop)
    {
        await using var db = fixture.CreateContext();
        return await db.Tenants.Where(t => t.Id == shop).Select(t => t.LogoImageKey).SingleAsync();
    }

    private async Task<int> SeedAsync(string? logoKey)
    {
        await using var db = fixture.CreateContext();
        var tenant = new Tenant { Name = "Goldman", LogoImageKey = logoKey };
        db.Tenants.Add(tenant);
        await db.SaveChangesAsync();
        return tenant.Id;
    }

    private sealed class RecordingLogos : ITenantLogoStorage
    {
        private int _saved;

        public bool Refuse { get; set; }
        public List<string> Deleted { get; } = [];

        public Task<Result<string>> SaveAsync(int tenantId, Stream content, CancellationToken cancellationToken) =>
            Task.FromResult(
                Refuse
                    ? Result.Failure<string>(Error.Validation("Image.Invalid", "Not an image."))
                    : Result.Success($"logo-{++_saved}")
            );

        public Task DeleteAsync(string key, CancellationToken cancellationToken)
        {
            Deleted.Add(key);
            return Task.CompletedTask;
        }
    }
}
