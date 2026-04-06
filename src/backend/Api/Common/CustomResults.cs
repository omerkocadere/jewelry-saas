using KuyumSmart.Application.Common.Interfaces;
using KuyumSmart.Application.Common.Models;

namespace KuyumSmart.Api.Common;

public static class CustomResults
{
    private static ILocalizer? _localizer;

    /// <summary>
    /// Call once at startup (Program.cs) so all endpoint handlers get localized error responses
    /// without needing <see cref="ILocalizer"/> injected into each handler.
    /// </summary>
    public static void Configure(ILocalizer localizer) => _localizer = localizer;

    /// <summary>
    /// Returns a ProblemDetails response. Detail is localized via <c>Accept-Language</c> header
    /// when <see cref="Configure"/> has been called at startup; falls back to raw description otherwise.
    /// </summary>
    public static IResult Problem(Result result)
    {
        if (result.IsSuccess)
        {
            throw new InvalidOperationException();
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
            ErrorType.Validation => error.Code,
            ErrorType.Problem => error.Code,
            ErrorType.NotFound => error.Code,
            ErrorType.Conflict => error.Code,
            ErrorType.Unauthorized => error.Code,
            ErrorType.Forbidden => error.Code,
            _ => "Server failure",
        };

    private static string GetDetail(Error error) => error.FormatMessage(error.DeveloperMessage);

    private static int GetStatusCode(ErrorType errorType) =>
        errorType switch
        {
            ErrorType.Validation or ErrorType.Problem => StatusCodes.Status400BadRequest,
            ErrorType.NotFound => StatusCodes.Status404NotFound,
            ErrorType.Conflict => StatusCodes.Status409Conflict,
            ErrorType.Unauthorized => StatusCodes.Status401Unauthorized,
            ErrorType.Forbidden => StatusCodes.Status403Forbidden,
            _ => StatusCodes.Status500InternalServerError,
        };

    private static Dictionary<string, object?> BuildExtensions(Result result)
    {
        if (result.Error is ValidationError validationError)
        {
            return new Dictionary<string, object?>
            {
                ["code"] = validationError.Code,
                ["errors"] = validationError.Errors.Select(e => new { e.Code, Message = _localizer?[e] }),
            };
        }

        return new Dictionary<string, object?> { ["code"] = result.Error.Code };
    }
}
