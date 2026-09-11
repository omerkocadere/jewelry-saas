namespace KuyumSmart.Domain.Common;

public record Error(string Code, string DeveloperMessage, ErrorType Type)
{
    public static readonly Error None = new(string.Empty, string.Empty, ErrorType.Failure);
    public static readonly Error NullValue = new("General.Null", "Null value was provided", ErrorType.Failure);

    /// <summary>
    /// Positional format arguments for {0}, {1}, … placeholders in localized message templates.
    /// Applied by <see cref="ApplyArgs"/> and by <c>Localizer</c> (which additionally logs malformed templates).
    /// </summary>
    public object[]? MessageArgs { get; init; }

    /// <summary>
    /// Machine-readable members the client needs alongside the sentence, emitted as RFC 9457
    /// extension members beside <c>code</c>.
    /// </summary>
    /// <remarks>
    /// <para><b>Figures, not prose.</b> <see cref="MessageArgs"/> already folds numbers <i>into</i> a
    /// localized sentence, and that is the right shape whenever one sentence is the whole answer. It
    /// is the wrong shape when the client has to lay the numbers out itself — a per-line loss table
    /// the POS draws from its own basket, formatted in the viewer's locale and labelled with the
    /// viewer's own words. Formatting them into a sentence server-side and then asking the client to
    /// parse it back out is how one fact ends up spelled two ways.</para>
    ///
    /// <para>Serialized by <c>System.Text.Json</c> exactly as handed over, so put DTOs here and never
    /// entities: this rides on a wire the caller does not control the shape of.</para>
    /// </remarks>
    public IReadOnlyDictionary<string, object?>? Extensions { get; init; }

    /// <summary>
    /// Per-field validation messages from FluentValidation.
    /// Non-null only on errors created via <see cref="FieldValidation"/>.
    /// When non-null, <c>CustomResults.Problem</c> emits <c>Results.ValidationProblem</c> instead of <c>Results.Problem</c>.
    /// </summary>
    public IReadOnlyDictionary<string, string[]>? ValidationErrors { get; init; }

    /// <summary>
    /// Substitutes <see cref="MessageArgs"/> into <paramref name="localizedTemplate"/> at {0}, {1}, …
    /// Falls back to the raw template on <see cref="FormatException"/> (malformed translation strings).
    /// Callers with logging capability (e.g. <c>Localizer</c>) should format directly to capture the warning.
    /// </summary>
    public string ApplyArgs(string localizedTemplate) =>
        MessageArgs is { Length: > 0 } ? SafeFormat(localizedTemplate, MessageArgs) : localizedTemplate;

    private static string SafeFormat(string template, object[] args)
    {
        try
        {
            return string.Format(template, args);
        }
        catch (FormatException)
        {
            return template;
        }
    }

    private static Error Create(string code, string developerMessage, ErrorType type, params ReadOnlySpan<object> args)
    {
        ArgumentException.ThrowIfNullOrEmpty(code);
        return new(code, developerMessage, type) { MessageArgs = args.Length > 0 ? args.ToArray() : null };
    }

    public static Error Failure(string code, string developerMessage, params ReadOnlySpan<object> args) =>
        Create(code, developerMessage, ErrorType.Failure, args);

    public static Error NotFound(string code, string developerMessage, params ReadOnlySpan<object> args) =>
        Create(code, developerMessage, ErrorType.NotFound, args);

    public static Error Problem(string code, string developerMessage, params ReadOnlySpan<object> args) =>
        Create(code, developerMessage, ErrorType.Problem, args);

    public static Error Validation(string code, string developerMessage, params ReadOnlySpan<object> args) =>
        Create(code, developerMessage, ErrorType.Validation, args);

    /// <summary>
    /// Builds a field-level validation error carrying per-field messages (e.g. from FluentValidation).
    /// <c>CustomResults.Problem</c> routes this to <c>Results.ValidationProblem</c>.
    /// </summary>
    public static Error FieldValidation(IReadOnlyDictionary<string, string[]> validationErrors) =>
        new("Validation", "One or more validation errors occurred.", ErrorType.Validation)
        {
            ValidationErrors = validationErrors,
        };

    public static Error Conflict(string code, string developerMessage, params ReadOnlySpan<object> args) =>
        Create(code, developerMessage, ErrorType.Conflict, args);

    public static Error Unauthorized(string code, string developerMessage, params ReadOnlySpan<object> args) =>
        Create(code, developerMessage, ErrorType.Unauthorized, args);

    public static Error Forbidden(string code, string developerMessage, params ReadOnlySpan<object> args) =>
        Create(code, developerMessage, ErrorType.Forbidden, args);

    public static Error ServiceUnavailable(string code, string developerMessage, params ReadOnlySpan<object> args) =>
        Create(code, developerMessage, ErrorType.ServiceUnavailable, args);

    /// <summary>For quota/balance shortfalls where the caller must pay or top up before retrying (e.g. an
    /// insufficient credit balance) — distinct from <see cref="Conflict"/>, which is for state conflicts.</summary>
    public static Error PaymentRequired(string code, string developerMessage, params ReadOnlySpan<object> args) =>
        Create(code, developerMessage, ErrorType.PaymentRequired, args);
}
