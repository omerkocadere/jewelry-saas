using KuyumSmart.Application.TenantCategorySettings.Common;
using KuyumSmart.Application.TenantCategorySettings.GetTenantCategorySettings;
using KuyumSmart.Application.TenantCategorySettings.RemoveTenantCategorySetting;
using KuyumSmart.Application.TenantCategorySettings.UpdateTenantCategorySetting;

namespace KuyumSmart.Api.Endpoints;

public class TenantCategorySettings : IEndpointGroup
{
    public static void Map(RouteGroupBuilder groupBuilder)
    {
        groupBuilder
            .MapGet(GetTenantCategorySettings, "tenant-category-settings")
            .Produces<List<TenantCategorySettingDto>>(StatusCodes.Status200OK)
            .RequireAuthorization(SecurityExtensions.TenantAdminOrSuperAdminPolicy);

        groupBuilder
            .MapPut(UpdateTenantCategorySetting, "tenant-category-settings")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .RequireAuthorization(SecurityExtensions.TenantAdminPolicy);

        groupBuilder
            .MapDelete(RemoveTenantCategorySetting, "tenant-category-settings/{categoryId:int}")
            .Produces(StatusCodes.Status204NoContent)
            .RequireAuthorization(SecurityExtensions.TenantAdminPolicy);
    }

    /// <summary>Get tenant-specific category profit margin overrides</summary>
    internal static async Task<IResult> GetTenantCategorySettings(ISender sender)
    {
        var result = await sender.Send(new GetTenantCategorySettingsQuery());
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Update tenant-specific profit margin for a category</summary>
    internal static async Task<IResult> UpdateTenantCategorySetting(
        ISender sender,
        UpdateTenantCategorySettingCommand command
    )
    {
        var result = await sender.Send(command);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    /// <summary>Remove tenant-specific profit margin override</summary>
    internal static async Task<IResult> RemoveTenantCategorySetting(ISender sender, int categoryId)
    {
        var result = await sender.Send(new RemoveTenantCategorySettingCommand(categoryId));
        return result.Match(Results.NoContent, CustomResults.Problem);
    }
}
