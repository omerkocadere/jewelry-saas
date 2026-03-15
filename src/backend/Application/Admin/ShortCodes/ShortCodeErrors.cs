namespace KuyumSmart.Application.Admin.ShortCodes;

public static class ShortCodeErrors
{
    public static readonly Error EncodeInvalidInput = Error.Validation(
        "ShortCode.Encode.InvalidInput",
        "Input values are out of the valid range for short code encoding."
    );

    public static readonly Error EncodeFailed = Error.Failure("ShortCode.Encode.Failed", "Short code creation failed.");

    public static readonly Error DecodeInvalidFormat = Error.Validation(
        "ShortCode.Decode.InvalidFormat",
        "The short code format is invalid."
    );

    public static readonly Error DecodeFailed = Error.Failure("ShortCode.Decode.Failed", "Short code decode failed.");
}
