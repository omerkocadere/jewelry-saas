using FluentValidation.TestHelper;
using KuyumSmart.Application.Common.Options;
using KuyumSmart.Application.Compliance.Identification;
using KuyumSmart.Application.Compliance.Identification.RecordIdentityVerification;
using KuyumSmart.Domain.Compliance;
using KuyumSmart.Domain.Counterparties;
using KuyumSmart.Tests.TestSupport;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Tests.Compliance;

public class RecordIdentityVerificationCommandValidatorTests
{
    private static readonly string Jpeg = Convert.ToBase64String([0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3]);
    private static readonly string Png = Convert.ToBase64String([0x89, 0x50, 0x4E, 0x47, 1, 2, 3]);
    private static readonly string Pdf = Convert.ToBase64String([0x25, 0x50, 0x44, 0x46, 1, 2, 3]);

    private static RecordIdentityVerificationCommandValidator Validator(int maxBytes = 5_000_000) =>
        new(
            new FakeLocalizer(),
            Options.Create(new IdentificationOptions { MaxEvidenceBytes = maxBytes }),
            new FixedTimeProvider(new DateTimeOffset(2026, 10, 12, 9, 0, 0, TimeSpan.Zero))
        );

    private static RecordIdentityVerificationCommand Command(
        string? evidence = null,
        string contentType = "image/jpeg",
        IdentificationMethod method = IdentificationMethod.PrefilledFormSigned,
        bool originalSeen = true,
        string? disclosure = null,
        CounterpartyType type = CounterpartyType.Individual,
        string? documentFront = null,
        string? documentFrontType = null,
        string? documentBack = null,
        string? documentBackType = null
    ) =>
        new(
            7,
            type,
            "Ahmet Örnek",
            "12345678950",
            null,
            null,
            "Kapalıçarşı 1",
            null,
            null,
            null,
            null,
            new IdentityDetailsDto(
                new DateOnly(1980, 1, 1),
                false,
                null,
                null,
                IdentityDocumentType.NationalIdCard,
                "A12B34567",
                "Esnaf"
            ),
            new RepresentativeDto(null, null, null, new IdentityDetailsDto(null, false, null, null, null, null, null)),
            originalSeen,
            method,
            evidence ?? Jpeg,
            contentType,
            disclosure ?? PrivacyNotice.Version,
            documentFront,
            documentFrontType,
            documentBack,
            documentBackType
        );

    [Fact]
    public async Task ACompleteRequest_HasNoErrors() =>
        (await Validator().TestValidateAsync(Command())).ShouldNotHaveAnyValidationErrors();

    [Fact]
    public async Task ABirthDateOfToday_IsRefused_InTheCountersWords()
    {
        var command = Command() with
        {
            Details = new IdentityDetailsDto(
                new DateOnly(2026, 10, 12),
                false,
                null,
                null,
                IdentityDocumentType.NationalIdCard,
                "A12B34567",
                "Esnaf"
            ),
        };

        (await Validator().TestValidateAsync(command))
            .ShouldHaveValidationErrorFor(x => x.Details.BirthDate)
            .WithErrorMessage("Identification.Validation.BirthDateInFuture");
    }

    [Fact]
    public async Task AnUnknownMethod_IsRefused_InTheCountersWords() =>
        (await Validator().TestValidateAsync(Command() with { Method = (IdentificationMethod)99 }))
            .ShouldHaveValidationErrorFor(x => x.Method)
            .WithErrorMessage("Identification.Validation.ValueInvalid");

    [Fact]
    public async Task AnEmptyEvidence_IsRefused() =>
        (await Validator().TestValidateAsync(Command(evidence: ""))).ShouldHaveValidationErrorFor(x => x.Evidence);

    [Theory]
    [InlineData("text/plain")]
    [InlineData("image/gif")]
    [InlineData("")]
    public async Task AnUnknownContentType_IsRefused(string contentType) =>
        (await Validator().TestValidateAsync(Command(contentType: contentType))).ShouldHaveValidationErrorFor(x =>
            x.EvidenceContentType
        );

    [Fact]
    public async Task BytesThatDisagreeWithTheirType_AreRefused()
    {
        // A PDF's bytes declared as a JPEG.
        var result = await Validator().TestValidateAsync(Command(evidence: Pdf, contentType: "image/jpeg"));

        result.ShouldHaveValidationErrorFor(x => x.Evidence);
    }

    [Fact]
    public async Task EachTypeOfEvidence_IsAcceptedWithItsOwnBytes()
    {
        (
            await Validator().TestValidateAsync(Command(evidence: Jpeg, contentType: "image/jpeg"))
        ).ShouldNotHaveAnyValidationErrors();
        (
            await Validator().TestValidateAsync(Command(evidence: Pdf, contentType: "application/pdf"))
        ).ShouldNotHaveAnyValidationErrors();
        (
            await Validator()
                .TestValidateAsync(
                    Command(evidence: Png, contentType: "image/png", method: IdentificationMethod.SignedOnScreen)
                )
        ).ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public async Task ADataUrlPrefix_IsTolerated() =>
        (
            await Validator().TestValidateAsync(Command(evidence: "data:image/jpeg;base64," + Jpeg))
        ).ShouldNotHaveAnyValidationErrors();

    [Fact]
    public async Task ADrawnSignature_MustBeAPng()
    {
        var result = await Validator().TestValidateAsync(Command(method: IdentificationMethod.SignedOnScreen));

        result.ShouldHaveValidationErrorFor(x => x.EvidenceContentType);
    }

    [Fact]
    public async Task EvidenceOverTheLimit_IsRefused()
    {
        var big = Convert.ToBase64String([0xFF, 0xD8, 0xFF, .. new byte[100_000]]);

        var result = await Validator(maxBytes: 100_000).TestValidateAsync(Command(evidence: big));

        result.ShouldHaveValidationErrorFor(x => x.Evidence);
    }

    [Fact]
    public async Task EvidenceExactlyAtTheLimit_IsAccepted()
    {
        // The size is read off the base64 without decoding it, so the edge is worth pinning.
        var exact = Convert.ToBase64String([0xFF, 0xD8, 0xFF, .. new byte[99_997]]);

        (
            await Validator(maxBytes: 100_000).TestValidateAsync(Command(evidence: exact))
        ).ShouldNotHaveAnyValidationErrors();
    }

    [Theory]
    [InlineData("not base64 !!")]
    [InlineData("/9j/")] // three bytes: a header and nothing behind it
    public async Task EvidenceThatIsNotAPictureOfAnySize_IsRefused(string evidence) =>
        (await Validator().TestValidateAsync(Command(evidence: evidence))).ShouldHaveValidationErrorFor(x =>
            x.Evidence
        );

    [Fact]
    public async Task TheOriginalNotSeen_IsRefused() =>
        (await Validator().TestValidateAsync(Command(originalSeen: false))).ShouldHaveValidationErrorFor(x =>
            x.OriginalDocumentSeen
        );

    [Fact]
    public async Task AnOldNotice_IsRefused() =>
        (await Validator().TestValidateAsync(Command(disclosure: "2020-01-01"))).ShouldHaveValidationErrorFor(x =>
            x.DisclosureVersion
        );

    [Fact]
    public async Task TheDocumentImages_AreAcceptedWhenTheyAreGoodAndWhenTheyAreNotThere()
    {
        // Neither: the images are the counter's option, not a requirement.
        (await Validator().TestValidateAsync(Command())).ShouldNotHaveAnyValidationErrors();

        var both = Command(
            documentFront: Jpeg,
            documentFrontType: "image/jpeg",
            documentBack: Pdf,
            documentBackType: "application/pdf"
        );
        (await Validator().TestValidateAsync(both)).ShouldNotHaveAnyValidationErrors();

        // A data-URL prefix is dropped here as it is for the evidence.
        var prefixed = Command(documentFront: "data:image/jpeg;base64," + Jpeg, documentFrontType: "image/jpeg");
        (await Validator().TestValidateAsync(prefixed)).ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public async Task ADocumentImage_WhoseBytesDisagreeWithItsType_IsRefused()
    {
        // A PDF's bytes declared as a PNG, on the back.
        var result = await Validator().TestValidateAsync(Command(documentBack: Pdf, documentBackType: "image/png"));

        result.ShouldHaveValidationErrorFor(x => x.DocumentBack);
    }

    [Fact]
    public async Task ADocumentImage_WithoutItsType_IsRefused()
    {
        var result = await Validator().TestValidateAsync(Command(documentFront: Jpeg));

        result.ShouldHaveValidationErrorFor(x => x.DocumentFront);
    }

    [Fact]
    public async Task ADocumentImageType_WithoutItsImage_IsRefused()
    {
        var result = await Validator().TestValidateAsync(Command(documentBackType: "image/jpeg"));

        result.ShouldHaveValidationErrorFor(x => x.DocumentBack);
    }

    [Fact]
    public async Task ADocumentImageOverTheLimit_IsRefused()
    {
        var big = Convert.ToBase64String([0xFF, 0xD8, 0xFF, .. new byte[100_000]]);

        var result = await Validator(maxBytes: 100_000)
            .TestValidateAsync(Command(documentFront: big, documentFrontType: "image/jpeg"));

        result.ShouldHaveValidationErrorFor(x => x.DocumentFront);
    }

    [Fact]
    public async Task ATypeOutsideTheEnum_IsRefused() =>
        (await Validator().TestValidateAsync(Command(type: (CounterpartyType)99))).ShouldHaveValidationErrorFor(x =>
            x.Type
        );
}
