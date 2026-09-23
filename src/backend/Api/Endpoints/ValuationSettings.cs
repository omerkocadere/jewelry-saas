using KuyumSmart.Application.Valuables.GetCoinRates;
using KuyumSmart.Application.Valuables.SaveCoinRates;
using KuyumSmart.Application.Valuables.Common;
using KuyumSmart.Application.ValuationSettings.Common;
using KuyumSmart.Application.ValuationSettings.GetSettings;
using KuyumSmart.Application.ValuationSettings.SaveSettings;

namespace KuyumSmart.Api.Endpoints;

/// <summary>
/// What the shop buys, sells and counts metal at — its milyem sheet for scrap and its has multipliers
/// for sarrafiye.
/// </summary>
/// <remarks>
/// <para><b>This is the shop's margin, so every verb is TenantAdmin.</b> Even the reads: a seller who
/// could see the buying milyem could work out the markup on every trade they ring up, and unlike a
/// price list it is not something the shop shows anyone.</para>
///
/// <para>The counter never calls this. Pricing goes through <c>Valuations</c>, which resolves these
/// rates server-side and returns a price — so a seller gets the number without ever holding the
/// spread that produced it.</para>
///
/// <para>Coins live here rather than under <c>GoldCoins</c>, which is the catalog every counter screen
/// reads: these are the shop's own figures, and they belong beside the scrap sheet they are the twin
/// of.</para>
/// </remarks>
public sealed class ValuationSettings : IEndpointGroup
{
    public static void Map(RouteGroupBuilder groupBuilder)
    {
        var admin = groupBuilder.MapGroup(string.Empty).RequireAuthorization(SecurityExtensions.TenantAdminPolicy);

        admin.MapGet(GetValuationSettings, string.Empty).Produces<ValuationSettingsDto>(StatusCodes.Status200OK);

        admin
            .MapPut(SaveValuationSettings, string.Empty)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);

        admin.MapGet(GetCoinRates, "coin-rates").Produces<IReadOnlyList<CoinRateDto>>(StatusCodes.Status200OK);

        admin
            .MapPut(SaveCoinRates, "coin-rates")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    /// <summary>The shop's scrap milyem, complete with defaults</summary>
    internal static async Task<IResult> GetValuationSettings(ISender sender)
    {
        var result = await sender.Send(new GetValuationSettingsQuery());
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Replace the whole scrap rate sheet</summary>
    internal static async Task<IResult> SaveValuationSettings(SaveValuationSettingsCommand command, ISender sender)
    {
        var result = await sender.Send(command);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    /// <summary>The shop's sarrafiye has multipliers, complete with catalog defaults</summary>
    internal static async Task<IResult> GetCoinRates(ISender sender)
    {
        var result = await sender.Send(new GetCoinRatesQuery());
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Replace the whole sarrafiye sheet</summary>
    internal static async Task<IResult> SaveCoinRates(SaveCoinRatesCommand command, ISender sender)
    {
        var result = await sender.Send(command);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }
}
