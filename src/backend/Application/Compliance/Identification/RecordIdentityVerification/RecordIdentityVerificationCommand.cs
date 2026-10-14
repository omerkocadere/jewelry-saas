using KuyumSmart.Application.Compliance.Common;
using KuyumSmart.Application.Counterparties.Common;
using KuyumSmart.Domain.Compliance;
using KuyumSmart.Domain.Counterparties;

namespace KuyumSmart.Application.Compliance.Identification.RecordIdentityVerification;

/// <summary>Records an identification (kimlik tespiti) taken at the counter: the card's identity fields as they were checked,
/// the signature or the form's photo, and the notice that was shown.</summary>
/// <param name="OriginalDocumentSeen">The seller's own word that they saw the original document. Always <c>true</c>: a
/// box that can be left unticked is not a record of anything.</param>
/// <param name="Evidence">Base64: the drawn signature as a PNG, or a photo or PDF of the signed form. A
/// <c>data:…;base64,</c> prefix is dropped.</param>
/// <param name="DisclosureVersion">The notice's version the customer was shown — <see cref="PrivacyNotice.Version"/>.</param>
/// <param name="DocumentFront">Optional: a photo of the ID document's front, base64, judged by the rules the evidence is.
/// The counter may take it or not; the identification is complete without it.</param>
/// <param name="DocumentBack">Optional: the back, as <paramref name="DocumentFront"/>.</param>
/// <remarks>
/// <para><b>Complete or not at all.</b> The card's fields are applied, the card is checked for what it still lacks, and a
/// card that lacks something is not saved: nothing is written, and the problems come back field by field.</para>
/// <para><b>A handwritten form carries the rest.</b> Only the name and the TCKN/VKN are typed, for the freeze-list check
/// to read; the card keeps whatever else it already held — the boxes the form does not show are not blanked.</para>
/// </remarks>
public sealed record RecordIdentityVerificationCommand(
    int CounterpartyId,
    CounterpartyType Type,
    string FullName,
    string? NationalId,
    string? TaxNumber,
    string? TaxOffice,
    string? Address,
    string? City,
    string? PhoneNumber,
    string? TradeRegistryNumber,
    string? ActivitySubject,
    IdentityDetailsDto Details,
    RepresentativeDto Representative,
    bool OriginalDocumentSeen,
    IdentificationMethod Method,
    string Evidence,
    string EvidenceContentType,
    string DisclosureVersion,
    string? DocumentFront = null,
    string? DocumentFrontContentType = null,
    string? DocumentBack = null,
    string? DocumentBackContentType = null
) : ICommand<int>, ITenantScoped, ICounterpartyIdentityFields;

internal sealed class RecordIdentityVerificationCommandHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    ILocalizer localizer,
    IComplianceScreening screening,
    ILogger<RecordIdentityVerificationCommandHandler> logger
) : ICommandHandler<RecordIdentityVerificationCommand, int>
{
    public async Task<Result<int>> Handle(
        RecordIdentityVerificationCommand request,
        CancellationToken cancellationToken
    )
    {
        var tenantId = currentUser.TenantId!.Value;

        // A supplier's card is not a seller's to reach: to them it is not there, which is also the answer for one that
        // does not exist.
        var card = await context
            .Counterparties.VisibleTo(currentUser)
            .FirstOrDefaultAsync(c => c.Id == request.CounterpartyId, cancellationToken);
        if (card is null)
            return Result.Failure<int>(CounterpartyErrors.NotFound(request.CounterpartyId));

        if (card.Type != request.Type)
            return Result.Failure<int>(IdentificationErrors.TypeMismatch);

        var identityChanged = CardScreening.IdentityDiffers(
            card,
            request.FullName,
            request.NationalId,
            request.TaxNumber
        );

        var applied = await ApplyAsync(card, request, cancellationToken);
        if (applied.IsFailure)
            return Result.Failure<int>(applied.Error);

        var problems = IdentityRequirements.Problems(card, request.Method);
        if (problems.Count > 0)
        {
            // The card was changed in memory to be judged; none of it is kept.
            context.ChangeTracker.Clear();
            return Result.Failure<int>(Error.FieldValidation(FieldErrors(problems)));
        }

        var verification = IdentityVerification.Record(
            tenantId,
            card.Id,
            IdentitySnapshot.Of(card, request.Method),
            request.Method,
            Evidence.Decode(request.Evidence),
            request.EvidenceContentType,
            request.DisclosureVersion,
            currentUser.UserId!.Value,
            currentUser.FullName,
            timeProvider.GetUtcNow(),
            ImageOf(request.DocumentFront, request.DocumentFrontContentType),
            ImageOf(request.DocumentBack, request.DocumentBackContentType)
        );
        context.IdentityVerifications.Add(verification);

        // One save: the card's fields and the record of having checked them stand together or not at all.
        await context.SaveChangesAsync(cancellationToken);

        if (identityChanged)
            await CardScreening.ScreenQuietlyAsync(screening, logger, tenantId, card.Id, cancellationToken);

        return verification.Id;
    }

    /// <summary>An optional image the validator has already judged: both halves, or none.</summary>
    private static (byte[] Content, string ContentType)? ImageOf(string? image, string? contentType) =>
        string.IsNullOrEmpty(image) || contentType is null ? null : (Evidence.Decode(image), contentType);

    private async Task<Result> ApplyAsync(
        Counterparty card,
        RecordIdentityVerificationCommand request,
        CancellationToken cancellationToken
    )
    {
        card.FullName = request.FullName.Trim();

        if (request.Method == IdentificationMethod.HandwrittenForm)
        {
            // Only what the freeze-list check reads, and whether the person is a foreigner (who has no TCKN to ask for). The
            // form's photo holds the rest, and the boxes it does not show are not blanked on the card.
            card.Identity = card.Identity with
            {
                IsForeignNational = request.Details.IsForeignNational,
            };
            if (card.Type == CounterpartyType.Corporate)
                card.TaxNumber = request.TaxNumber.TrimToNull();
            else
                card.NationalId = request.NationalId.TrimToNull();
            return Result.Success();
        }

        var phone = await CounterpartyPhone.CheckAsync(
            context,
            card.Id,
            card.PhoneNumber,
            request.PhoneNumber,
            cancellationToken
        );
        if (phone.IsFailure)
            return Result.Failure(phone.Error);

        card.NationalId = request.NationalId.TrimToNull();
        card.TaxNumber = request.TaxNumber.TrimToNull();
        card.TaxOffice = request.TaxOffice.TrimToNull();
        card.Address = request.Address.TrimToNull();
        card.City = request.City.TrimToNull();
        card.PhoneNumber = phone.Value;
        card.TradeRegistryNumber = request.TradeRegistryNumber.TrimToNull();
        card.ActivitySubject = request.ActivitySubject.TrimToNull();
        card.Identity = IdentityMapping.ToDetails(request.Details);
        card.Representative =
            card.Type == CounterpartyType.Corporate
                ? IdentityMapping.ToRepresentative(request.Representative)
                : new RepresentativeIdentity();
        return Result.Success();
    }

    private Dictionary<string, string[]> FieldErrors(IReadOnlyList<IdentityProblem> problems) =>
        problems
            .GroupBy(p => p.Field)
            .ToDictionary(
                g => g.Key,
                g =>
                    g.Select(p =>
                            localizer[
                                p.Kind switch
                                {
                                    IdentityProblemKind.NotATurkishIdNumber =>
                                        "Identification.Field.NotATurkishIdNumber",
                                    IdentityProblemKind.NotATaxNumber => "Identification.Field.NotATaxNumber",
                                    IdentityProblemKind.DocumentNotAccepted =>
                                        "Identification.Field.DocumentNotAccepted",
                                    _ => "Identification.Field.Missing",
                                }
                            ]
                        )
                        .Distinct()
                        .ToArray()
            );
}
