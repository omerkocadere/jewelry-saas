namespace KuyumSmart.Domain.Common;

public record Error(string Code, string DeveloperMessage, ErrorType Type)
{
    public static readonly Error None = new(string.Empty, string.Empty, ErrorType.Failure);
    public static readonly Error NullValue = new("General.Null", "Null value was provided", ErrorType.Failure);

    /// <summary>
    /// Optional parameters for string.Format interpolation in localized messages.
    /// Use indices {0}, {1}, … in JSON resource values.
    /// </summary>
    public object[]? Parameters { get; init; }

    /// <summary>
    /// Field-keyed validation messages. Only populated via <see cref="Validation(IReadOnlyDictionary{string, string[]})"/>.
    /// When non-null, <c>CustomResults.Problem</c> emits <c>Results.ValidationProblem</c> instead of <c>Results.Problem</c>.
    /// </summary>
    public IReadOnlyDictionary<string, string[]>? Fields { get; init; }

    /// <summary>
    /// Formats <paramref name="template"/> by substituting <see cref="Parameters"/> at indices {0}, {1}, …
    /// Falls back to the raw template on <see cref="FormatException"/> (malformed translation strings).
    /// </summary>
    public string FormatMessage(string template) =>
        Parameters is { Length: > 0 } ? SafeFormat(template, Parameters) : template;

    private static string SafeFormat(string template, object[] parameters)
    {
        try
        {
            return string.Format(template, parameters);
        }
        catch (FormatException)
        {
            return template;
        }
    }

    private static Error Create(
        string code,
        string developerMessage,
        ErrorType type,
        params ReadOnlySpan<object> parameters
    ) => new(code, developerMessage, type) { Parameters = parameters.Length > 0 ? parameters.ToArray() : null };

    public static Error Failure(string code, string developerMessage, params ReadOnlySpan<object> parameters) =>
        Create(code, developerMessage, ErrorType.Failure, parameters);

    public static Error NotFound(string code, string developerMessage, params ReadOnlySpan<object> parameters) =>
        Create(code, developerMessage, ErrorType.NotFound, parameters);

    public static Error Problem(string code, string developerMessage, params ReadOnlySpan<object> parameters) =>
        Create(code, developerMessage, ErrorType.Problem, parameters);

    public static Error Validation(string code, string developerMessage, params ReadOnlySpan<object> parameters) =>
        Create(code, developerMessage, ErrorType.Validation, parameters);

    /// <summary>Builds a field-level validation error carrying per-field messages (e.g. from FluentValidation).</summary>
    public static Error Validation(IReadOnlyDictionary<string, string[]> fields) =>
        new("Validation", "One or more validation errors occurred.", ErrorType.Validation) { Fields = fields };

    public static Error Conflict(string code, string developerMessage, params ReadOnlySpan<object> parameters) =>
        Create(code, developerMessage, ErrorType.Conflict, parameters);

    public static Error Unauthorized(string code, string developerMessage, params ReadOnlySpan<object> parameters) =>
        Create(code, developerMessage, ErrorType.Unauthorized, parameters);

    public static Error Forbidden(string code, string developerMessage, params ReadOnlySpan<object> parameters) =>
        Create(code, developerMessage, ErrorType.Forbidden, parameters);

    public static Error ServiceUnavailable(
        string code,
        string developerMessage,
        params ReadOnlySpan<object> parameters
    ) => Create(code, developerMessage, ErrorType.ServiceUnavailable, parameters);
}
