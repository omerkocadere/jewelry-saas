using KuyumSmart.Application.Marketplace.Invoicing.Common;

namespace KuyumSmart.Application.Marketplace.Invoicing.RemovePayFlexAccount;

/// <summary>Forgets the shop's PayFlex account. A shop invoicing through it goes back to the demo.</summary>
public sealed record RemovePayFlexAccountCommand : ICommand<InvoicingSettingsDto>, ITenantScoped;

internal sealed class RemovePayFlexAccountCommandHandler(InvoicingSettingsService settings)
    : ICommandHandler<RemovePayFlexAccountCommand, InvoicingSettingsDto>
{
    public Task<Result<InvoicingSettingsDto>> Handle(RemovePayFlexAccountCommand request, CancellationToken cancellationToken) =>
        settings.ChangeAsync(
            s =>
            {
                s.ClearPayFlexAccount();
                return Result.Success();
            },
            cancellationToken
        );
}
