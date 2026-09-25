using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Tests.Vaults;

/// <summary>
/// The kasa a store is opened with: what it is called, and that it stays in its store.
/// </summary>
public class StoreKasaNameTests
{
    [Fact]
    public void TheKasaIsNamedAfterItsStore()
    {
        // Vault names are unique across the tenant, so a second branch's "Mağaza Kasası" would collide
        // with the first; the store's own name is what tells two kasas apart in an admin's list.
        Assert.Equal("Avcılar Kasası", StoreKasa.NameFor("{0} Kasası", "Avcılar"));
    }

    [Fact]
    public void ALongStoreName_IsCutSoTheWholeNameFitsTheColumn()
    {
        // A store name may run to 200 characters and a vault name to 100. Cutting the whole string
        // instead would drop "Kasası" — the one word that says what the row is.
        var name = StoreKasa.NameFor("{0} Kasası", new string('A', 150));

        Assert.Equal(StoreKasa.MaxNameLength, name.Length);
        Assert.EndsWith(" Kasası", name);
    }

    [Fact]
    public void ATakenName_IsNumbered_WithinTheColumn()
    {
        Assert.Equal("Merkez Kasası (2)", StoreKasa.Numbered("Merkez Kasası", 2));

        var numbered = StoreKasa.Numbered(new string('A', StoreKasa.MaxNameLength), 12);

        Assert.Equal(StoreKasa.MaxNameLength, numbered.Length);
        Assert.EndsWith(" (12)", numbered);
    }

    [Fact]
    public void OpeningAStoresKasa_MarksItAsTheStores()
    {
        var kasa = Vault.OpenStoreDefault(new Store { Id = 3, TenantId = 1, Name = "Avcılar" }, "Avcılar Kasası");

        Assert.True(kasa.IsStoreDefault);
        Assert.Equal(VaultKind.Drawer, kasa.Kind);
        Assert.Equal(3, kasa.StoreId);
        Assert.Equal(1, kasa.TenantId);
        Assert.True(kasa.IsActive);
    }

    [Fact]
    public void AnOrdinaryDrawer_IsNoStoresKasa()
    {
        Assert.False(Vault.OpenDrawer("Vitrin", storeId: 3).IsStoreDefault);
    }

    [Fact]
    public void AKasa_StaysInItsStore()
    {
        // Moving it would leave its own store with none for the counter to start on, and give the
        // other store two — which the unique index would then refuse at save, as a 500.
        var kasa = Vault.OpenStoreDefault(new Store { Id = 3, Name = "Avcılar" }, "Avcılar Kasası");

        Assert.Equal(VaultErrors.StoreDefaultStaysInItsStore, kasa.MoveTo(4).Error);
        Assert.Equal(3, kasa.StoreId);

        Assert.True(kasa.MoveTo(3).IsSuccess);
        Assert.Equal(3, kasa.StoreId);
    }

    [Fact]
    public void AnOrdinaryDrawer_StillMoves()
    {
        var drawer = Vault.OpenDrawer("Vitrin", storeId: 3);

        drawer.MoveTo(4);

        Assert.Equal(4, drawer.StoreId);
    }
}
