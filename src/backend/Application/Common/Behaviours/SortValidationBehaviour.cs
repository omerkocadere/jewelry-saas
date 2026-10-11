namespace KuyumSmart.Application.Common.Behaviours;

/// <summary>
/// Refuses a paged list asked for an order it does not offer this caller (<see cref="QueryParamsBase.SortableBy"/>),
/// before its handler runs.
/// </summary>
/// <remarks>
/// <para><b>One gate for every list</b>, so a list cannot be left open by a validator nobody wrote: most lists
/// have none. A list that declares no columns takes no order at all, and one that declares some takes only
/// those — never an expression, never a column it withholds from this caller.</para>
///
/// <para>A 400 rather than a 500. The text used to reach Dynamic LINQ as it came, and a column that did not
/// exist was a parser's exception with its stack trace in the answer.</para>
/// </remarks>
public sealed class SortValidationBehaviour<TRequest, TResponse>(ICurrentUser currentUser)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
    where TResponse : IOperationResult
{
    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken
    )
    {
        if (
            request is QueryParamsBase { OrderBy: { } orderBy } list
            && !string.IsNullOrWhiteSpace(orderBy)
            && list.SortableBy(currentUser).Translate(orderBy) is null
        )
        {
            return (TResponse)TResponse.CreateFailure(ListErrors.SortNotOffered);
        }

        return await next(cancellationToken);
    }
}
