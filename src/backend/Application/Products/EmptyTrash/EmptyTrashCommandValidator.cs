namespace KuyumSmart.Application.Products.EmptyTrash;

public class EmptyTrashCommandValidator : AbstractValidator<EmptyTrashCommand>
{
    public EmptyTrashCommandValidator()
    {
        RuleFor(x => x.TenantId)
            .GreaterThan(0)
            .When(x => x.TenantId.HasValue)
            .WithMessage("TenantId must be a positive integer.");

        RuleFor(x => x.StoreId)
            .GreaterThan(0)
            .When(x => x.StoreId.HasValue)
            .WithMessage("StoreId must be a positive integer.");
    }
}
