using KuyumSmart.Application.CardCommissions.Common;
using KuyumSmart.Application.CardCommissions.GetCardCommissions;
using KuyumSmart.Application.CardCommissions.SaveCardCommissions;

namespace KuyumSmart.Api.Endpoints;

/// <summary>
/// What each of the tenant's POS terminals charges for each instalment run.
/// </summary>
/// <remarks>
/// <para><b>The read is open to the counter; only the write is TenantAdmin.</b> That is deliberately
/// the opposite split from <c>ValuationSettings</c> next door, where even the GET is admin-only. A
/// milyem spread is the tenant's own margin and a seller who could read it could work out the markup on
/// every trade. A card commission is the <i>bank's</i> published rate on a slip the seller is holding
/// — they have been typing it by hand into every card line all along, and a sheet they cannot read is
/// a sheet that cannot pre-fill anything.</para>
///
/// <para>Writing is another matter: the rate decides what the tenant is recorded as having received,
/// so setting it belongs with whoever signed the merchant agreement.</para>
/// </remarks>
public sealed class CardCommissions : IEndpointGroup
{
    public static void Map(RouteGroupBuilder groupBuilder)
    {
        groupBuilder
            .MapGet(GetCardCommissions, string.Empty)
            .RequireAuthorization(SecurityExtensions.AnyTenantRolePolicy)
            .Produces<IReadOnlyList<BankCardCommissionsDto>>(StatusCodes.Status200OK);

        groupBuilder
            .MapPut(SaveCardCommissions, string.Empty)
            .RequireAuthorization(SecurityExtensions.TenantAdminPolicy)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    /// <summary>Every active terminal's commission sheet, empty rows and all</summary>
    internal static async Task<IResult> GetCardCommissions(ISender sender)
    {
        var result = await sender.Send(new GetCardCommissionsQuery());
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Replace the commission sheets for the terminals named</summary>
    internal static async Task<IResult> SaveCardCommissions(SaveCardCommissionsCommand command, ISender sender)
    {
        var result = await sender.Send(command);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }
}
