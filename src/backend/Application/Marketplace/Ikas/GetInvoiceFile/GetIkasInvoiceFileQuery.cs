using KuyumSmart.Application.Common.Interfaces.Marketplace;
using KuyumSmart.Application.Marketplace.Ikas.Common;

namespace KuyumSmart.Application.Marketplace.Ikas.GetInvoiceFile;

/// <summary>The PDF of an invoice recorded on an ikas order.</summary>
public sealed record GetIkasInvoiceFileQuery(string OrderId, string InvoiceId)
    : IQuery<IkasInvoiceFile>,
        ITenantScoped;

internal sealed class GetIkasInvoiceFileQueryHandler(
    IkasCredentialsReader credentialsReader,
    IIkasClient ikas,
    ICurrentUser currentUser
)
    : IQueryHandler<GetIkasInvoiceFileQuery, IkasInvoiceFile>
{
    public async Task<Result<IkasInvoiceFile>> Handle(GetIkasInvoiceFileQuery request, CancellationToken cancellationToken)
    {
        var credentials = await credentialsReader.ReadAsync(currentUser.TenantId!.Value, cancellationToken);
        return credentials.IsFailure
            ? Result.Failure<IkasInvoiceFile>(credentials.Error)
            : await ikas.DownloadInvoiceAsync(credentials.Value, request.OrderId, request.InvoiceId, cancellationToken);
    }
}
