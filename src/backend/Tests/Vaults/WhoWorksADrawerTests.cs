using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Tests.Vaults;

/// <summary>
/// Pins the predicate that decides who may work a drawer: <see cref="Vault.WorkedBy"/>.
/// </summary>
/// <remarks>
/// <para>This is the whole authorization rule for a drawer, and it cannot be a claim: a user belongs
/// to one store at most and <c>store_id</c> carries that single value, but two or three sellers share
/// one drawer and one seller works several. So it is a row — <see cref="VaultUser"/> — with one
/// exception the store itself owns: its own kasa, which everyone standing in the store works.</para>
///
/// <para>The failure mode is silent either way. Too wide, a seller from the next branch reads and
/// empties a drawer that is not theirs; too narrow, a new seller cannot take the first lira at their
/// own counter. Neither response looks any different from a correct one.</para>
///
/// <para>Compiled and run in memory here; every read composes the same expression into SQL, which
/// the SQL tests in <c>StoreKasaTests</c> exercise end to end.</para>
/// </remarks>
public class WhoWorksADrawerTests
{
    private const int Avcilar = 1;
    private const int Kadikoy = 2;

    private static bool Works(Vault vault, int? userId, int? storeId) =>
        Vault.WorkedBy(userId, storeId).Compile()(vault);

    private static Vault Drawer(params int[] userIds)
    {
        var vault = Vault.OpenDrawer("A", Avcilar);

        foreach (var id in userIds)
            vault.AssignedUsers.Add(new VaultUser { UserId = id });

        return vault;
    }

    private static Vault Kasa() => Vault.OpenStoreDefault(new Store { Id = Avcilar, Name = "Avcılar" }, "Avcılar Kasası");

    [Fact]
    public void AnAssignedUser_WorksTheDrawer()
    {
        Assert.True(Works(Drawer(7, 9), userId: 7, storeId: Avcilar));
    }

    [Fact]
    public void AnUnassignedUser_DoesNot_EvenInTheSameStore()
    {
        // The bug this exists for: a seller from the next counter reading and emptying a drawer that
        // is not theirs, with nothing in the response to say so. Standing in the same store is not
        // enough for an ordinary drawer — only the kasa is the store's.
        Assert.False(Works(Drawer(7, 9), userId: 8, storeId: Avcilar));
    }

    [Fact]
    public void ADrawerWithNobodyOnIt_AdmitsNobody()
    {
        // Legitimate for a safe — an admin still reaches it, by the separate rule in VaultAccess.
        Assert.False(Works(Drawer(), userId: 7, storeId: Avcilar));
    }

    [Fact]
    public void TheStoresKasa_IsWorkedByEveryoneInTheStore()
    {
        // Nobody assigned, and still the first collection a new seller takes has somewhere to land.
        Assert.True(Works(Kasa(), userId: 42, storeId: Avcilar));
    }

    [Fact]
    public void AnotherStoresKasa_IsNotTheirs()
    {
        Assert.False(Works(Kasa(), userId: 42, storeId: Kadikoy));
    }

    [Fact]
    public void AKasa_StillAdmitsWhoeverIsAssignedToIt()
    {
        // An admin may hand a kasa to somebody from another branch — covering a shift, say — and the
        // assignment keeps meaning what it means on every other drawer.
        var kasa = Kasa();
        kasa.AssignedUsers.Add(new VaultUser { UserId = 42 });

        Assert.True(Works(kasa, userId: 42, storeId: Kadikoy));
    }

    [Fact]
    public void SomeoneWithNoStore_WorksNoKasa()
    {
        // A null store must never match: a kasa always has one, but an unsaved one does not yet, and
        // null meeting null would hand it to every storeless caller.
        var unsaved = Vault.OpenStoreDefault(new Store { Name = "Yeni" }, "Yeni Kasası");

        Assert.False(Works(unsaved, userId: 42, storeId: null));
        Assert.False(Works(Kasa(), userId: 42, storeId: null));
    }

    [Fact]
    public void AnAnonymousCaller_WorksNothing()
    {
        // Null is what an unauthenticated or SuperAdmin session carries — no user and no store. It must
        // never match a row, least of all by colliding with a default.
        Assert.False(Works(Drawer(7), userId: null, storeId: null));
        Assert.False(Works(Drawer(), userId: null, storeId: null));
        Assert.False(Works(Kasa(), userId: null, storeId: null));
    }
}
