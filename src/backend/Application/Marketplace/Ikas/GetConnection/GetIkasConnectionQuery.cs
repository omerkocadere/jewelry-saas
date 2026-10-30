using KuyumSmart.Application.Marketplace.Ikas.Common;

namespace KuyumSmart.Application.Marketplace.Ikas.GetConnection;

/// <summary>Whether the tenant's ikas store is connected, and usable on this server. Never calls ikas.</summary>
public sealed record GetIkasConnectionQuery : IQuery<IkasConnectionDto>, ITenantScoped;

internal sealed class GetIkasConnectionQueryHandler(IkasCredentialsReader credentialsReader, ICurrentUser currentUser)
    : IQueryHandler<GetIkasConnectionQuery, IkasConnectionDto>
{
    public async Task<Result<IkasConnectionDto>> Handle(
        GetIkasConnectionQuery request,
        CancellationToken cancellationToken
    )
    {
        // Opened only to learn whether it opens: a secret written under another environment's key is a connection the
        // screen must ask the owner to make again.
        return
            await credentialsReader.OpenAsync(currentUser.TenantId!.Value, cancellationToken)
                is (var connection, var secret)
            ? IkasConnectionDto.Connected(connection, requiresReconnect: secret is null)
            : IkasConnectionDto.None;
    }
}
