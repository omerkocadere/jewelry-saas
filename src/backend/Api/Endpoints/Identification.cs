using KuyumSmart.Application.Compliance.Identification;
using KuyumSmart.Application.Compliance.Identification.GetCounterpartyIdentity;
using KuyumSmart.Application.Compliance.Identification.GetCounterpartyVerifications;
using KuyumSmart.Application.Compliance.Identification.GetPrivacyNotice;
using KuyumSmart.Application.Compliance.Identification.GetVerification;
using KuyumSmart.Application.Compliance.Identification.GetVerificationFile;
using KuyumSmart.Application.Compliance.Identification.RecordIdentityVerification;
using KuyumSmart.Domain.Compliance;

namespace KuyumSmart.Api.Endpoints;

/// <summary>Identification at the counter (kimlik tespiti): the privacy notice, a card's identity, recording a verification, and reading the records back.</summary>
/// <remarks>
/// Taking an identification is for every tenant role, not the owner alone: it is the seller at the counter who takes a
/// customer's identity. Which cards a seller may reach is checked in the handlers (a supplier's card is not theirs to
/// see), not by the policy. Reading the records back — what was kept, and the signed form — is the owner's alone.
/// </remarks>
public sealed class Identification : IEndpointGroup
{
    public static void Map(RouteGroupBuilder groupBuilder)
    {
        var counter = groupBuilder.MapGroup(string.Empty).RequireAuthorization(SecurityExtensions.AnyTenantRolePolicy);

        counter.MapGet(GetPrivacyNotice, "privacy-notice").Produces<PrivacyNoticeDto>(StatusCodes.Status200OK);

        // A customer's identity on the counter's shared phone: the browser keeps none of it, as for the owner's reads.
        counter
            .MapGet(GetCounterpartyIdentity, "counterparties/{counterpartyId:int}")
            .AddEndpointFilter<NoStoreEndpointFilter>()
            .Produces<CounterpartyIdentityDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound);

        counter
            .MapPost(RecordIdentityVerification, "verifications")
            .Produces<int>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        // What the owner reads back is a person's identity and the photo of their ID: the browser keeps none of it.
        var owner = groupBuilder
            .MapGroup(string.Empty)
            .RequireAuthorization(SecurityExtensions.TenantAdminPolicy)
            .AddEndpointFilter<NotWhileImpersonatingEndpointFilter>()
            .AddEndpointFilter<NoStoreEndpointFilter>();

        owner
            .MapGet(GetCounterpartyVerifications, "counterparties/{counterpartyId:int}/verifications")
            .Produces<List<VerificationListItemDto>>(StatusCodes.Status200OK);

        owner
            .MapGet(GetVerification, "verifications/{id:int}")
            .Produces<VerificationDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound);

        owner
            .MapGet(DownloadVerificationFile, "verifications/{id:int}/files/{file}")
            .Produces<Stream>(StatusCodes.Status200OK, "application/octet-stream")
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    /// <summary>Get the privacy notice shown at identification</summary>
    internal static async Task<IResult> GetPrivacyNotice(ISender sender) =>
        (await sender.Send(new GetPrivacyNoticeQuery())).Match(Results.Ok, CustomResults.Problem);

    /// <summary>Get a card's identity for identification</summary>
    internal static async Task<IResult> GetCounterpartyIdentity(int counterpartyId, ISender sender) =>
        (await sender.Send(new GetCounterpartyIdentityQuery(counterpartyId))).Match(Results.Ok, CustomResults.Problem);

    /// <summary>Record an identification at the counter</summary>
    internal static async Task<IResult> RecordIdentityVerification(
        RecordIdentityVerificationCommand command,
        ISender sender
    ) =>
        (await sender.Send(command)).Match(
            id => Results.Created($"/api/Identification/verifications/{id}", id),
            CustomResults.Problem
        );

    /// <summary>List a customer's identification records</summary>
    internal static async Task<IResult> GetCounterpartyVerifications(int counterpartyId, ISender sender) =>
        (await sender.Send(new GetCounterpartyVerificationsQuery(counterpartyId))).Match(
            Results.Ok,
            CustomResults.Problem
        );

    /// <summary>Get one identification record</summary>
    internal static async Task<IResult> GetVerification(int id, ISender sender) =>
        (await sender.Send(new GetVerificationQuery(id))).Match(Results.Ok, CustomResults.Problem);

    /// <summary>Download an identification record's signed form, signature or ID image</summary>
    internal static async Task<IResult> DownloadVerificationFile(int id, VerificationFile file, ISender sender) =>
        (await sender.Send(new GetVerificationFileQuery(id, file))).Match(
            stored => Results.File(stored.Content, stored.ContentType, stored.FileName),
            CustomResults.Problem
        );
}
