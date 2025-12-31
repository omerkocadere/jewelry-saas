using KuyumSmart.Api.Extensions;
using KuyumSmart.Application.TenantCategorySettings.Common;
using KuyumSmart.Application.TenantCategorySettings.GetTenantCategorySettings;
using KuyumSmart.Application.TenantCategorySettings.RemoveTenantCategorySetting;
using KuyumSmart.Application.TenantCategorySettings.UpdateTenantCategorySetting;

namespace KuyumSmart.Api.Endpoints;

public class TenantCategorySettings : EndpointGroupBase
{
    public override void Map(RouteGroupBuilder groupBuilder)
    {
        groupBuilder
            .MapGet(GetTenantCategorySettings, "tenant-category-settings")
            .WithName("GetTenantCategorySettings")
            .WithSummary("Get tenant-specific category profit margin overrides")
            .Produces<List<TenantCategorySettingDto>>(200)
            .RequireAuthorization(policy => policy.RequireRole(Roles.SuperAdmin, Roles.Admin));

        groupBuilder
            .MapPut(UpdateTenantCategorySetting, "tenant-category-settings")
            .WithName("UpdateTenantCategorySetting")
            .WithSummary("Update tenant-specific profit margin for a category")
            .Produces(204)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .RequireAuthorization(policy => policy.RequireRole(Roles.Admin));

        groupBuilder
            .MapDelete(RemoveTenantCategorySetting, "tenant-category-settings/{categoryId:int}")
            .WithName("RemoveTenantCategorySetting")
            .WithSummary("Remove tenant-specific profit margin override")
            .Produces(204)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .RequireAuthorization(policy => policy.RequireRole(Roles.Admin));
    }

    private static async Task<IResult> GetTenantCategorySettings(ISender sender)
    {
        var result = await sender.Send(new GetTenantCategorySettingsQuery());
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    private static async Task<IResult> UpdateTenantCategorySetting(
        ISender sender,
        UpdateTenantCategorySettingCommand command
    )
    {
        var result = await sender.Send(command);
        return result.Match(() => Results.NoContent(), CustomResults.Problem);
    }

    private static async Task<IResult> RemoveTenantCategorySetting(ISender sender, int categoryId)
    {
        var result = await sender.Send(new RemoveTenantCategorySettingCommand { CategoryId = categoryId });
        return result.Match(() => Results.NoContent(), CustomResults.Problem);
    }
}
