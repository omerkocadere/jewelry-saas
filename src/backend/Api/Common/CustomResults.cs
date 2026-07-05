namespace KuyumSmart.Api.Common;

public static class CustomResults
{
    private static volatile ILocalizer? _localizer;

    /// <summary>
    /// Call once at startup (Program.cs) so all endpoint handlers get localized error responses
    /// without needing <see cref="ILocalizer"/> injected into each handler.
    /// </summary>
    public static void Configure(ILocalizer localizer) => _localizer = localizer;

    /// <summary>
    /// Returns a ProblemDetails response appropriate for the result's failure type:
    /// <list type="bullet">
    ///   <item><description>Field validation errors (<c>Error.ValidationErrors</c> not null) → <c>Results.ValidationProblem</c> (RFC 9457 + <c>HttpValidationProblemDetails</c> format)</description></item>
    ///   <item><description>Domain <see cref="Error"/> → <c>Results.Problem</c> with localized <c>detail</c> and <c>code</c> extension</description></item>
    /// </list>
    /// </summary>
    public static IResult Problem(Result result)
    {
        if (result.IsSuccess)
        {
            throw new InvalidOperationException("Problem() called on a successful result.");
        }

        if (result.Error.ValidationErrors is not null)
        {
            return Results.ValidationProblem(
                errors: result.Error.ValidationErrors.ToDictionary(kv => kv.Key, kv => kv.Value),
                extensions: BuildExtensions(result)
            );
        }

        return BuildProblem(result, localizedDetail: _localizer?[result.Error]);
    }

    private static IResult BuildProblem(Result result, string? localizedDetail)
    {
        return Results.Problem(
            title: GetTitle(result.Error),
            detail: localizedDetail ?? GetDetail(result.Error),
            statusCode: GetStatusCode(result.Error.Type),
            extensions: BuildExtensions(result)
        );
    }

    private static string GetTitle(Error error) =>
        error.Type switch
        {
            ErrorType.Validation => "Validation Error",
            ErrorType.Problem => "Bad Request",
            ErrorType.NotFound => "Not Found",
            ErrorType.Conflict => "Conflict",
            ErrorType.Unauthorized => "Unauthorized",
            ErrorType.Forbidden => "Forbidden",
            ErrorType.ServiceUnavailable => "Service Unavailable",
            ErrorType.PaymentRequired => "Payment Required",
            ErrorType.Failure => "Internal Server Error",
            _ => "Internal Server Error",
        };

    private static string GetDetail(Error error) => error.ApplyArgs(error.DeveloperMessage);

    private static int GetStatusCode(ErrorType errorType) =>
        errorType switch
        {
            ErrorType.Validation or ErrorType.Problem => StatusCodes.Status400BadRequest,
            ErrorType.NotFound => StatusCodes.Status404NotFound,
            ErrorType.Conflict => StatusCodes.Status409Conflict,
            ErrorType.Unauthorized => StatusCodes.Status401Unauthorized,
            ErrorType.Forbidden => StatusCodes.Status403Forbidden,
            ErrorType.ServiceUnavailable => StatusCodes.Status503ServiceUnavailable,
            ErrorType.PaymentRequired => StatusCodes.Status402PaymentRequired,
            ErrorType.Failure => StatusCodes.Status500InternalServerError,
            _ => StatusCodes.Status500InternalServerError,
        };

    private static Dictionary<string, object?> BuildExtensions(Result result) => new() { ["code"] = result.Error.Code };
}
