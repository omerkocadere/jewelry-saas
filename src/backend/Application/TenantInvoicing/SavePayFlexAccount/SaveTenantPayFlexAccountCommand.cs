using System.Text.Json.Serialization;
using KuyumSmart.Application.Common.Interfaces.Invoicing;
using KuyumSmart.Application.Common.Interfaces.Security;
using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Application.TenantInvoicing.Common;
using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Application.TenantInvoicing.SavePayFlexAccount;

/// <summary>Saves a tenant's PayFlex account — or replaces the one saved.</summary>
/// <param name="TenantId">The tenant. Taken from the route.</param>
/// <param name="InstitutionId">PayFlex's institution code (<i>kurum kodu</i>).</param>
/// <param name="Password">Stored encrypted; never read back to a screen.</param>
/// <param name="OnlineEArchivePrefix">The three characters the e-Arşiv invoices of online orders start with — an internet-sale prefix. Empty for a tenant with no online orders.</param>
/// <param name="CounterEArchivePrefix">The three characters the e-Arşiv invoices of counter sales start with — a normal-sale prefix. Empty for a tenant that invoices no fiş.</param>
/// <param name="EInvoicePrefix">The three characters e-Fatura invoice numbers start with.</param>
/// <param name="EInvoiceSenderAlias">The sender unit (<i>gönderici birim</i>) e-Fatura invoices go out under.</param>
/// <param name="EArchiveSenderAlias">The sender unit e-Arşiv invoices go out under. Not the e-Fatura one: PayFlex refuses an invoice sent under the other kind's.</param>
/// <remarks>At least one of the two e-Arşiv prefixes is needed: an account with neither could invoice nobody but a registered company.</remarks>
public sealed record SaveTenantPayFlexAccountCommand(
    [property: JsonIgnore] int TenantId,
    PayFlexEnvironment Environment,
    long InstitutionId,
    string Username,
    string Password,
    string? OnlineEArchivePrefix,
    string? CounterEArchivePrefix,
    string EInvoicePrefix,
    string EInvoiceSenderAlias,
    string EArchiveSenderAlias
) : ICommand<TenantInvoicingDto>;

internal sealed class SaveTenantPayFlexAccountCommandHandler(
    TenantInvoicingService tenants,
    InvoicingSettingsService settings,
    IPayFlexClient payFlex,
    ISecretProtector protector,
    TimeProvider timeProvider
) : ICommandHandler<SaveTenantPayFlexAccountCommand, TenantInvoicingDto>
{
    public async Task<Result<TenantInvoicingDto>> Handle(
        SaveTenantPayFlexAccountCommand request,
        CancellationToken cancellationToken
    )
    {
        // Before anything is asked of PayFlex: a wrong tenant is no reason to send it a password.
        if (await tenants.EnsureExistsAsync(request.TenantId, cancellationToken) is { IsFailure: true } missing)
            return Result.Failure<TenantInvoicingDto>(missing.Error);

        // A live account is not even checked on a server that does not issue live invoices: checking is a call to the
        // tenant's real PayFlex account.
        if (
            request.Environment == PayFlexEnvironment.Live
            && settings.EnsureAllowed(InvoicingMode.PayFlexLive) is { IsFailure: true } locked
        )
            return Result.Failure<TenantInvoicingDto>(locked.Error);

        // Trimmed: a pasted value carries the line break or space the copy put around it.
        var credentials = new PayFlexCredentials(
            request.Environment,
            request.InstitutionId,
            request.Username.Trim(),
            request.Password.Trim()
        );
        var prefixes = new PayFlexPrefixes(
            Prefix(request.OnlineEArchivePrefix),
            Prefix(request.CounterEArchivePrefix),
            Prefix(request.EInvoicePrefix)!
        );

        // Asked of PayFlex first: an account it refuses is never saved, so a typo cannot replace a working one — and a
        // prefix it does not have for the institution, which would fail every invoice, is refused now rather than then.
        var verified = await payFlex.VerifyAsync(credentials, prefixes, cancellationToken);
        if (verified.IsFailure)
            return Result.Failure<TenantInvoicingDto>(verified.Error);

        // Sealed for the tenant it will be opened for: the same ciphertext copied into another tenant's row will not open there.
        var protectedPassword = protector.Protect(
            credentials.Password,
            InvoicingSettings.SecretPurpose(request.TenantId)
        );
        var account = new PayFlexAccount(
            request.Environment,
            request.InstitutionId,
            credentials.Username,
            prefixes.OnlineEArchive,
            prefixes.CounterEArchive,
            prefixes.EInvoice,
            request.EInvoiceSenderAlias.Trim(),
            request.EArchiveSenderAlias.Trim()
        );

        return await tenants.ChangeAsync(
            request.TenantId,
            s => s.SetPayFlexAccount(account, protectedPassword, timeProvider.GetUtcNow()),
            cancellationToken
        );
    }

    /// <summary>A prefix as PayFlex has it — upper case, nothing around it — or null for one left empty.</summary>
    private static string? Prefix(string? typed) => typed.TrimToNull()?.ToUpperInvariant();
}
