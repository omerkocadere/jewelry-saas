namespace KuyumSmart.Application.OrderTracking.Places.GetPlaces;

/// <summary>Turkey's provinces with their districts — the order form's two lists, the second narrowed by the first.</summary>
public sealed record GetTurkeyPlacesQuery : IQuery<IReadOnlyList<TurkeyCity>>, ITenantScoped;

internal sealed class GetTurkeyPlacesQueryHandler : IQueryHandler<GetTurkeyPlacesQuery, IReadOnlyList<TurkeyCity>>
{
    public Task<Result<IReadOnlyList<TurkeyCity>>> Handle(
        GetTurkeyPlacesQuery request,
        CancellationToken cancellationToken
    ) => Task.FromResult(Result.Success(TurkeyPlaces.Cities));
}
