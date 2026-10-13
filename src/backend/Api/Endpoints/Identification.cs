using KuyumSmart.Application.Compliance.Identification;
using KuyumSmart.Application.Compliance.Identification.GetCounterpartyIdentity;
using KuyumSmart.Application.Compliance.Identification.GetPrivacyNotice;
using KuyumSmart.Application.Compliance.Identification.RecordIdentityVerification;

namespace KuyumSmart.Api.Endpoints;

/// <summary>Identification at the counter (kimlik tespiti): the privacy notice, a card's identity, and recording a verification.</summary>
/// <remarks>
/// For every tenant role, not the owner alone: it is the seller at the counter who takes a customer's identity. Which
/// cards a seller may reach is checked in the handlers (a supplier's card is not theirs to see), not by the policy.
/// </remarks>
public sealed class Identification : IEndpointGroup
{
    public static void Map(RouteGroupBuilder groupBuilder)
    {
        var counter = groupBuilder.MapGroup(string.Empty).RequireAuthorization(SecurityExtensions.AnyTenantRolePolicy);

        counter.MapGet(GetPrivacyNotice, "privacy-notice").Produces<PrivacyNoticeDto>(StatusCodes.Status200OK);

        counter
            .MapGet(GetCounterpartyIdentity, "counterparties/{counterpartyId:int}")
            .Produces<CounterpartyIdentityDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound);

        counter
            .MapPost(RecordIdentityVerification, "verifications")
            .Produces<int>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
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
}
