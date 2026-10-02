using KuyumSmart.Application.Common.Interfaces.Invoicing;
using KuyumSmart.Application.Common.Interfaces.Security;
using KuyumSmart.Application.Marketplace.Invoicing.Common;
using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Application.Marketplace.Invoicing.SavePayFlexAccount;

/// <summary>Saves the shop's PayFlex account — or replaces the one saved.</summary>
/// <param name="InstitutionId">PayFlex's institution code (<i>kurum kodu</i>).</param>
/// <param name="Password">Stored encrypted; never read back to a screen.</param>
/// <param name="EArchivePrefix">The three characters e-Arşiv invoice numbers start with.</param>
/// <param name="EInvoicePrefix">The three characters e-Fatura invoice numbers start with.</param>
/// <param name="SenderAlias">The shop's e-Fatura sender unit (<i>gönderici birim</i>).</param>
public sealed record SavePayFlexAccountCommand(
    PayFlexEnvironment Environment,
    long InstitutionId,
    string Username,
    string Password,
    string EArchivePrefix,
    string EInvoicePrefix,
    string SenderAlias
) : ICommand<InvoicingSettingsDto>, ITenantScoped;

internal sealed class SavePayFlexAccountCommandHandler(
    InvoicingSettingsService settings,
    OrderInvoiceIssuer issuer,
    IPayFlexClient payFlex,
    ISecretProtector protector,
    ICurrentUser currentUser,
    TimeProvider timeProvider
) : ICommandHandler<SavePayFlexAccountCommand, InvoicingSettingsDto>
{
    public async Task<Result<InvoicingSettingsDto>> Handle(SavePayFlexAccountCommand request, CancellationToken cancellationToken)
    {
        // A live account is not even checked on a server that does not issue live invoices: checking is a call to the
        // shop's real PayFlex account.
        if (request.Environment == PayFlexEnvironment.Live
            && issuer.EnsureAllowed(InvoicingMode.PayFlexLive) is { IsFailure: true } locked)
            return Result.Failure<InvoicingSettingsDto>(locked.Error);

        // Trimmed: a pasted value carries the line break or space the copy put around it.
        var credentials = new PayFlexCredentials(
            request.Environment,
            request.InstitutionId,
            request.Username.Trim(),
            request.Password.Trim()
        );
        var eArchivePrefix = request.EArchivePrefix.Trim().ToUpperInvariant();
        var eInvoicePrefix = request.EInvoicePrefix.Trim().ToUpperInvariant();

        // Asked of PayFlex first: an account it refuses is never saved, so a typo cannot replace a working one — and a
        // prefix it does not have for the institution, which would fail every invoice, is refused now rather than then.
        var verified = await payFlex.VerifyAsync(credentials, eArchivePrefix, eInvoicePrefix, cancellationToken);
        if (verified.IsFailure)
            return Result.Failure<InvoicingSettingsDto>(verified.Error);

        var protectedPassword = protector.Protect(
            credentials.Password,
            InvoicingSettings.SecretPurpose(currentUser.TenantId!.Value)
        );
        var account = new PayFlexAccount(
            request.Environment,
            request.InstitutionId,
            credentials.Username,
            eArchivePrefix,
            eInvoicePrefix,
            request.SenderAlias.Trim()
        );

        return await settings.ChangeAsync(
            s =>
            {
                s.SetPayFlexAccount(account, protectedPassword, timeProvider.GetUtcNow());
                return Result.Success();
            },
            cancellationToken
        );
    }
}
