using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.VaultTransfers.Create;

public class CreateVaultTransferCommandValidator : AbstractValidator<CreateVaultTransferCommand>
{
    public CreateVaultTransferCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.SourceVaultId).GreaterThan(0).WithName(localizer["PropertyName.VaultId"]);
        RuleFor(x => x.TargetVaultId).GreaterThan(0).WithName(localizer["PropertyName.TargetVault"]);

        RuleFor(x => x.Items).NotEmpty().WithName(localizer["PropertyName.Items"]);

        RuleForEach(x => x.Items)
            .ChildRules(line =>
            {
                // A positive magnitude. Which drawer the line is on carries the direction; a minus sign
                // here would move value the way nobody asked for.
                line.RuleFor(i => i.Quantity).GreaterThan(0).WithName(localizer["PropertyName.Quantity"]);

                line.RuleFor(i => i.Kind).IsInEnum().WithName(localizer["PropertyName.Kind"]);

                // Exactly one discriminator, of the right family for its kind. Without this a line can
                // claim to be 22-karat US dollars, and nothing downstream — pricing, has conversion,
                // the morning count — has an answer for it.
                line.RuleFor(i => i)
                    .Must(i => i.Asset.IsValid())
                    .WithName(localizer["PropertyName.Kind"])
                    .WithMessage(localizer["Valuable.InvalidReference"]);
            });

        RuleFor(x => x.Description).MaximumLength(500).WithName(localizer["PropertyName.Description"]);
    }
}
