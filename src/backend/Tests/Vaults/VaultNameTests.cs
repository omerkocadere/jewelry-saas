using KuyumSmart.Application.Vaults.CreateVault;
using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Domain.Vaults;
using KuyumSmart.Tests.TestSupport;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.Vaults;

/// <summary>
/// A vault's name is one per tenant, compared in Turkish case, as PROD's collation compares it: by the handler,
/// which asks the database, and by the unique index behind it.
/// </summary>
/// <remarks>
/// <para>The most used of the names the database keeps unique: every drawer, every bank account and every store's
/// kasa (<c>StoreKasa.OpenAsync</c>) is checked against the one index on <c>Vaults (TenantId, Name)</c>, and a
/// drawer and an account are picked from the same transfer list, so one name has to mean one place.</para>
/// <para>A tenant of its own, with a store and its drawer "Işıklı Vitrin", removed when the test ends.</para>
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class VaultNameTests(SqlServerFixture fixture) : IAsyncLifetime
{
    private const string Drawer = "Işıklı Vitrin";

    private FakeCurrentUser _owner = null!;
    private int _storeId;

    public async Task InitializeAsync()
    {
        // Stores carry a real foreign key to the tenant, so the tenant is a row.
        var tenant = new Tenant { Name = $"Vault names {Guid.NewGuid():N}" };
        await using (var db = fixture.CreateContext())
        {
            db.Tenants.Add(tenant);
            await db.SaveChangesAsync();
        }

        _owner = FakeCurrentUser.OnTenant(tenant.Id);
        await using (var db = fixture.CreateContext(_owner))
        {
            var store = new Store { Name = "Avcılar" };
            db.Stores.Add(store);
            await db.SaveChangesAsync();
            _storeId = store.Id;

            db.Vaults.Add(Vault.OpenDrawer(Drawer, store.Id));
            await db.SaveChangesAsync();
        }
    }

    public async Task DisposeAsync()
    {
        await using var db = fixture.CreateContext(_owner);
        await db.Vaults.IgnoreQueryFilters().Where(v => v.TenantId == _owner.TenantId).ExecuteDeleteAsync();
        await db.Stores.IgnoreQueryFilters().Where(s => s.TenantId == _owner.TenantId).ExecuteDeleteAsync();
        await db.Tenants.IgnoreQueryFilters().Where(t => t.Id == _owner.TenantId).ExecuteDeleteAsync();
    }

    /// <summary>
    /// "IŞIKLI VİTRİN" and "ışıklı vitrin" are "Işıklı Vitrin" in Turkish capitals and small letters, so a drawer of
    /// either name is refused as the one already there.
    /// </summary>
    /// <remarks>
    /// A name lowered in C# before it is compared slips past the handler: <c>ToLowerInvariant</c> makes
    /// "IŞIKLI VİTRİN" "işikli vitrin", another name in Turkish.
    /// </remarks>
    [RequiresDockerFact]
    public async Task ANameInTurkishCapitalsOrSmallLetters_IsTheNameAlreadyThere()
    {
        foreach (var name in new[] { "IŞIKLI VİTRİN", "ışıklı vitrin" })
        {
            await using var db = fixture.CreateContext(_owner);
            var opened = await new CreateVaultCommandHandler(db, TimeProvider.System).Handle(
                new CreateVaultCommand(name, null, null, _storeId, null),
                CancellationToken.None
            );

            Assert.True(opened.IsFailure, $"\"{name}\" was opened beside \"{Drawer}\"");
            Assert.Equal("Vault.Name.AlreadyExists", opened.Error.Code);
        }
    }

    /// <summary>A row written past the handler is refused by the index, which compares as the handler asks.</summary>
    [RequiresDockerFact]
    public async Task TheIndexRefusesTheNameInTurkishCapitals()
    {
        await using var db = fixture.CreateContext(_owner);
        db.Vaults.Add(Vault.OpenDrawer("IŞIKLI VİTRİN", _storeId));

        var refused = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        var duplicate = Assert.IsType<SqlException>(refused.InnerException);
        Assert.Equal(2601, duplicate.Number);
        Assert.Contains("IX_Vaults_TenantId_Name", duplicate.Message);
    }
}
