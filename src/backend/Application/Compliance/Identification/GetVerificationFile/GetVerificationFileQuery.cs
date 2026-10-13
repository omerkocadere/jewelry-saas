using KuyumSmart.Application.Compliance.Reviews;
using KuyumSmart.Domain.Compliance;

namespace KuyumSmart.Application.Compliance.Identification.GetVerificationFile;

/// <summary>One of the files an identification kept — the signature or the signed form's photo, or a photo of the ID
/// document's front or back — as a file.</summary>
/// <remarks>The owner's alone, in their own session (the endpoint's policy, and no impersonation). Read from the database and handed straight back — never to object
/// storage, a CDN or a log. A document image the counter did not take is not found, like a record that is not there.</remarks>
public sealed record GetVerificationFileQuery(int Id, VerificationFile File)
    : IQuery<VerificationFileContent>,
        ITenantScoped;

internal sealed class GetVerificationFileQueryHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : IQueryHandler<GetVerificationFileQuery, VerificationFileContent>
{
    private sealed record Stored(byte[]? Content, string? ContentType);

    public async Task<Result<VerificationFileContent>> Handle(
        GetVerificationFileQuery request,
        CancellationToken cancellationToken
    )
    {
        if (ComplianceAccess.Refusal(currentUser) is { } refusal)
            return Result.Failure<VerificationFileContent>(refusal);

        var record = context.IdentityVerifications.AsNoTracking().Where(v => v.Id == request.Id);

        // One column pair per request: the other photos stay in the database.
        var stored = request.File switch
        {
            VerificationFile.Evidence => await record
                .Select(v => new Stored(v.Evidence, v.EvidenceContentType))
                .FirstOrDefaultAsync(cancellationToken),
            VerificationFile.DocumentFront => await record
                .Select(v => new Stored(v.DocumentFront, v.DocumentFrontContentType))
                .FirstOrDefaultAsync(cancellationToken),
            VerificationFile.DocumentBack => await record
                .Select(v => new Stored(v.DocumentBack, v.DocumentBackContentType))
                .FirstOrDefaultAsync(cancellationToken),
            _ => null,
        };

        if (stored is not { Content: { } content, ContentType: { } contentType })
            return Result.Failure<VerificationFileContent>(IdentificationErrors.VerificationNotFound(request.Id));

        return new VerificationFileContent(content, contentType, FileNameOf(request, contentType));
    }

    private static string FileNameOf(GetVerificationFileQuery request, string contentType)
    {
        var part = request.File switch
        {
            VerificationFile.DocumentFront => "on-yuz",
            VerificationFile.DocumentBack => "arka-yuz",
            _ => "form",
        };
        return $"kimlik-{request.Id}-{part}.{Evidence.ExtensionOf(contentType)}";
    }
}
