namespace KuyumSmart.Infrastructure.Services.Label;

internal static class LabelErrors
{
    public static readonly Error ProductNull = Error.Validation(
        "Label.Generate.ProductNull",
        "Product cannot be null."
    );

    public static readonly Error ProductCodeMissing = Error.Validation(
        "Label.Generate.ProductCodeMissing",
        "Product code is required for label generation."
    );

    public static readonly Error PurityMissing = Error.Validation(
        "Label.Generate.PurityMissing",
        "Product purity is required for label generation."
    );

    public static readonly Error PurityInvalidForMetal = Error.Validation(
        "Label.Generate.PurityInvalidForMetal",
        "Product purity does not match its metal type."
    );

    public static readonly Error InvalidWeight = Error.Validation(
        "Label.Generate.InvalidWeight",
        "Product weight must be greater than zero."
    );

    public static readonly Error EmptyArray = Error.Validation(
        "Label.Generate.EmptyArray",
        "Product array cannot be empty."
    );

    public static Error ArrayLengthMismatch(int productsLength, int shortCodesLength) =>
        Error.Validation(
            "Label.Generate.ArrayLengthMismatch",
            "Product array length ({0}) must match short code array length ({1}).",
            productsLength,
            shortCodesLength
        );

    public static Error InvalidShortCodeInArray(int index) =>
        Error.Validation(
            "Label.Generate.InvalidShortCodeInArray",
            "Short code at index {0} is invalid: cannot be empty.",
            index
        );

    // No dynamic details — exception is already captured by logger.LogError.
    // Exposing raw ex.Message risks leaking internal file paths or library internals.
    public static readonly Error GenerationFailed = Error.Failure(
        "Label.Generate.Failed",
        "PDF generation failed. Please try again."
    );
}
