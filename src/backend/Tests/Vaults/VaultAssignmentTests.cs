using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Tests.Vaults;

/// <summary>
/// Pins the predicate that decides who may work a drawer.
/// </summary>
/// <remarks>
/// <para>This is the whole authorization rule for a drawer, and it is a row rather than a claim: a
/// user belongs to one store at most and <c>store_id</c> carries that single value, but two or three
/// sellers share one drawer and one seller works several. The relationship is many-to-many, so it
/// cannot ride in the token and no route guard or policy can answer it — only
/// <see cref="VaultUser"/> can, and only if a handler asks.</para>
///
/// <para>The failure mode is silent. A handler that forgets to ask gives every seller in the tenant
/// the run of every drawer, and the response looks exactly like a correct one.</para>
/// </remarks>
public class VaultAssignmentTests
{
    private static Vault Drawer(params int[] userIds)
    {
        var vault = Vault.OpenDrawer("A", storeId: 1);

        foreach (var id in userIds)
            vault.AssignedUsers.Add(new VaultUser { UserId = id });

        return vault;
    }

    [Fact]
    public void AnAssignedUser_MayWorkTheDrawer()
    {
        Assert.True(Drawer(7, 9).IsAssignedTo(7));
    }

    [Fact]
    public void AnUnassignedUser_MayNot()
    {
        // The bug this exists for: a seller from the next counter reading and emptying a drawer that
        // is not theirs, with nothing in the response to say so.
        Assert.False(Drawer(7, 9).IsAssignedTo(8));
    }

    [Fact]
    public void ADrawerWithNobodyOnIt_AdmitsNobody()
    {
        // Legitimate for a safe — an admin still reaches it, by the separate rule in VaultAccess.
        Assert.False(Drawer().IsAssignedTo(7));
    }

    [Fact]
    public void AnAnonymousCaller_MayNot()
    {
        // Null is what an unauthenticated or SuperAdmin session carries. It must never match a row,
        // least of all by colliding with a default.
        Assert.False(Drawer(7).IsAssignedTo(null));
    }

    [Fact]
    public void ADrawerAssignedToNobody_DoesNotMatchNull()
    {
        Assert.False(Drawer().IsAssignedTo(null));
    }
}
