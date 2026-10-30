using KuyumSmart.Application.PriceScreens.Common;
using KuyumSmart.Infrastructure.Authentication;

namespace KuyumSmart.Tests.PriceScreens;

/// <summary>What a TV's cookie says about it — and what it must not.</summary>
public class PriceScreenPrincipalTests
{
    private static readonly PairedScreen Screen = new(TenantId: 7, StoreId: 3, ScreenId: 11);

    /// <summary>A TV's principal names its tenant and its screen — not the store, which nothing on the screen's side reads.</summary>
    [Fact]
    public void AScreensPrincipal_CarriesItsTenant_AndItsScreen_AndNoStore()
    {
        var principal = PriceScreenAuthentication.CreatePrincipal(Screen);

        Assert.Equal<(int?, int?, int?)>(
            (7, null, 11),
            (principal.GetTenantId(), principal.GetStoreId(), principal.GetPriceScreenId())
        );
        Assert.True(principal.IsAuthenticated());
        Assert.Equal(PriceScreenAuthentication.Scheme, principal.Identity!.AuthenticationType);
    }

    /// <summary>A TV is nobody: no user id for the rate limiter or an audit stamp, no role for a policy.</summary>
    [Fact]
    public void AScreensPrincipal_IsNoUser_AndHoldsNoRole()
    {
        var principal = PriceScreenAuthentication.CreatePrincipal(Screen);

        Assert.Null(principal.GetUserId());
        Assert.Empty(principal.GetRoles());
    }

    [Fact]
    public void AStaffPrincipal_HasNoScreen() =>
        Assert.Null(new System.Security.Claims.ClaimsPrincipal().GetPriceScreenId());
}
