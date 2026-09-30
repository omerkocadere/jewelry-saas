namespace KuyumSmart.Application.Tenants.Logo;

/// <summary>Only that a file came. Whether it is an image, and of what size, the image decoder decides.</summary>
public class UploadTenantLogoCommandValidator : AbstractValidator<UploadTenantLogoCommand>
{
    public UploadTenantLogoCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.Content).NotNull().WithName(localizer["PropertyName.Logo"]);
    }
}
