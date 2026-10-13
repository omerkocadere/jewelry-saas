using KuyumSmart.Domain.Compliance;

namespace KuyumSmart.Application.Compliance.Identification.RecordIdentityVerification;

/// <summary>The shape of an identification request. Completeness is not here: it depends on the card's type and on the method,
/// and the handler asks <see cref="IdentityRequirements"/>.</summary>
public class RecordIdentityVerificationCommandValidator : AbstractValidator<RecordIdentityVerificationCommand>
{
    public RecordIdentityVerificationCommandValidator(
        ILocalizer localizer,
        IOptions<IdentificationOptions> options,
        TimeProvider timeProvider
    )
    {
        var details = new IdentityDetailsValidator(
            localizer,
            DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime)
        );

        RuleFor(x => x.CounterpartyId).GreaterThan(0).WithName(localizer["PropertyName.CounterpartyId"]);
        RuleFor(x => x.Type)
            .IsInEnum()
            .WithMessage(localizer["Identification.Validation.ValueInvalid"])
            .WithName(localizer["PropertyName.Type"]);

        // The lengths are the card's own columns (CounterpartyConfiguration).
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(200).WithName(localizer["PropertyName.FullName"]);
        RuleFor(x => x.NationalId)
            .Matches("^[0-9]{11}$")
            .When(x => !string.IsNullOrWhiteSpace(x.NationalId))
            .WithName(localizer["PropertyName.NationalId"]);
        RuleFor(x => x.TaxNumber).MaximumLength(20).WithName(localizer["PropertyName.TaxNumber"]);
        RuleFor(x => x.TaxOffice).MaximumLength(100).WithName(localizer["PropertyName.TaxOffice"]);
        RuleFor(x => x.Address).MaximumLength(500).WithName(localizer["PropertyName.Address"]);
        RuleFor(x => x.City).MaximumLength(100).WithName(localizer["PropertyName.City"]);
        RuleFor(x => x.PhoneNumber).MaximumLength(30).WithName(localizer["PropertyName.PhoneNumber"]);
        RuleFor(x => x.TradeRegistryNumber).MaximumLength(50).WithName(localizer["PropertyName.TradeRegistryNumber"]);
        RuleFor(x => x.ActivitySubject).MaximumLength(200).WithName(localizer["PropertyName.ActivitySubject"]);

        RuleFor(x => x.Details).NotNull().SetValidator(details);

        RuleFor(x => x.Representative).NotNull();
        When(
            x => x.Representative is not null,
            () =>
            {
                RuleFor(x => x.Representative.FullName).MaximumLength(200).WithName(localizer["PropertyName.FullName"]);
                RuleFor(x => x.Representative.NationalId)
                    .Matches("^[0-9]{11}$")
                    .When(x => !string.IsNullOrWhiteSpace(x.Representative.NationalId))
                    .WithName(localizer["PropertyName.NationalId"]);
                RuleFor(x => x.Representative.Address).MaximumLength(500).WithName(localizer["PropertyName.Address"]);
                RuleFor(x => x.Representative.Details).NotNull().SetValidator(details);
            }
        );

        RuleFor(x => x.Method).IsInEnum().WithMessage(localizer["Identification.Validation.ValueInvalid"]);

        RuleFor(x => x.OriginalDocumentSeen)
            .Equal(true)
            .WithMessage(localizer["Identification.Validation.OriginalNotSeen"]);

        RuleFor(x => x.EvidenceContentType)
            .Must(type => Evidence.AllowedTypes.Contains(type))
            .WithMessage(localizer["Identification.Validation.EvidenceInvalid"]);
        // A drawn signature is a PNG; the pad produces nothing else.
        RuleFor(x => x.EvidenceContentType)
            .Equal(Evidence.Png)
            .When(x => x.Method == IdentificationMethod.SignedOnScreen)
            .WithMessage(localizer["Identification.Validation.EvidenceInvalid"]);

        // The same rule for every image of the request. Judged without being decoded: its size comes off the text, and only
        // the first bytes are read for the type.
        IRuleBuilderOptions<RecordIdentityVerificationCommand, string> BeAnAcceptableImage(
            IRuleBuilder<RecordIdentityVerificationCommand, string> image,
            Func<RecordIdentityVerificationCommand, string?> contentType
        ) =>
            image
                .Must(
                    (command, bytes) =>
                        Evidence.IsAcceptable(bytes, contentType(command), options.Value.MaxEvidenceBytes)
                )
                .WithMessage(localizer["Identification.Validation.EvidenceInvalid"]);

        BeAnAcceptableImage(RuleFor(x => x.Evidence).NotEmpty(), x => x.EvidenceContentType);

        // The ID document's photos are the counter's option: absent is fine, and one that is there — or a type with no
        // picture behind it — must be as good as the evidence.
        BeAnAcceptableImage(RuleFor(x => x.DocumentFront!), x => x.DocumentFrontContentType)
            .When(x => IsGiven(x.DocumentFront, x.DocumentFrontContentType));
        BeAnAcceptableImage(RuleFor(x => x.DocumentBack!), x => x.DocumentBackContentType)
            .When(x => IsGiven(x.DocumentBack, x.DocumentBackContentType));

        RuleFor(x => x.DisclosureVersion)
            .Equal(PrivacyNotice.Version)
            .WithMessage(localizer["Identification.Validation.DisclosureOutdated"]);
    }

    private static bool IsGiven(string? image, string? contentType) =>
        !string.IsNullOrEmpty(image) || !string.IsNullOrEmpty(contentType);

    /// <summary>The person's details — the same rules for the customer and for a company's representative.</summary>
    private sealed class IdentityDetailsValidator : AbstractValidator<IdentityDetailsDto>
    {
        public IdentityDetailsValidator(ILocalizer localizer, DateOnly today)
        {
            RuleFor(d => d.BirthDate)
                .Must(date => date is null || date.Value < today)
                .WithMessage(localizer["Identification.Validation.BirthDateInFuture"])
                .WithName(localizer["PropertyName.BirthDate"]);
            RuleFor(d => d.DocumentType)
                .IsInEnum()
                .WithMessage(localizer["Identification.Validation.ValueInvalid"])
                .When(d => d.DocumentType is not null);
            RuleFor(d => d.Nationality).MaximumLength(100).WithName(localizer["PropertyName.Nationality"]);
            RuleFor(d => d.BirthPlace).MaximumLength(100).WithName(localizer["PropertyName.BirthPlace"]);
            RuleFor(d => d.DocumentNumber).MaximumLength(50).WithName(localizer["PropertyName.DocumentNumber"]);
            RuleFor(d => d.Occupation).MaximumLength(200).WithName(localizer["PropertyName.Occupation"]);
        }
    }
}
