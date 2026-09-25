using FluentValidation.Results;

namespace KuyumSmart.Application.Common.Behaviours;

public sealed class ValidationBehaviour<TRequest, TResponse>(IEnumerable<IValidator<TRequest>> validators)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
    where TResponse : IOperationResult
{
    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken
    )
    {
        var context = new ValidationContext<TRequest>(request);

        // Sequential, never Task.WhenAll — the same rule the query handlers follow, and for the same
        // reason. A validator may inject services, and some of them read: EnteredPureGoldRateValidator
        // asks the exchange rates for the last known figure before it will accept a hand-typed one. Two
        // validators for one request type would then run two reads concurrently on a scoped, single-
        // threaded DbContext, which fails as "a second operation was started" — a startling error a
        // long way from its cause, and one that only appears the day somebody splits a validator in
        // two. Nothing is lost: validators are fast, and they run one request at a time regardless.
        List<ValidationFailure> failures = [];

        foreach (var validator in validators)
        {
            var result = await validator.ValidateAsync(context, cancellationToken);

            if (!result.IsValid)
                failures.AddRange(result.Errors);
        }

        if (failures.Count == 0)
            return await next(cancellationToken);

        // Keys stay as the validator named them; CustomResults renames them for the wire.
        var fields = failures
            .GroupBy(f => f.PropertyName)
            .ToDictionary(g => g.Key, g => g.Select(f => f.ErrorMessage).Distinct().ToArray());

        return (TResponse)TResponse.CreateFailure(Error.FieldValidation(fields));
    }
}
