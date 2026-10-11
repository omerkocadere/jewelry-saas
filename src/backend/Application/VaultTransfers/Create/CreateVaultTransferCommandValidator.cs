using KuyumSmart.Application.Valuables.Common;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.VaultTransfers.Create;

public class CreateVaultTransferCommandValidator : AbstractValidator<CreateVaultTransferCommand>
{
    public CreateVaultTransferCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.SourceVaultId).GreaterThan(0).WithName(localizer["PropertyName.VaultId"]);
        RuleFor(x => x.TargetVaultId).GreaterThan(0).WithName(localizer["PropertyName.TargetVault"]);

        RuleFor(x => x.Items).NotEmpty().WithName(localizer["PropertyName.Items"]);

        // NotNull first: JSON binding never refuses a null element ("items": [null]), and a child
        // validator is not run on one — the handler would then dereference it and answer 500.
        RuleForEach(x => x.Items)
            .NotNull()
            .WithName(localizer["PropertyName.Items"])
            .SetValidator(new ValuableLineInputValidator(localizer));

        RuleFor(x => x.Description).MaximumLength(500).WithName(localizer["PropertyName.Description"]);
    }
}
