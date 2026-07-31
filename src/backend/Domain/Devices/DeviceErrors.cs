namespace KuyumSmart.Domain.Devices;

/// <summary>
/// Errors for the shared-secret gate in front of the endpoints the RFID handheld terminal calls.
/// There is no Device entity — devices are not modelled or persisted; this file exists so the gate's
/// error follows the same <c>{Concern}Errors</c> convention as the rest of the domain.
/// </summary>
public static class DeviceErrors
{
    /// <summary>
    /// Deliberately undifferentiated: the same 401 covers a missing header and a wrong one, so a caller
    /// probing the endpoint learns nothing about whether the header name or its value was the problem.
    /// </summary>
    public static readonly Error InvalidKey = Error.Unauthorized(
        "Device.Auth.InvalidKey",
        "A valid device key is required for this endpoint."
    );
}
