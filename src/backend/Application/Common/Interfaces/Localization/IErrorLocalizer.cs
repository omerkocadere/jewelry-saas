namespace KuyumSmart.Application.Common.Interfaces.Localization;

public interface IErrorLocalizer
{
    /// <summary>
    /// Returns the localized description for the given error.
    /// Uses <see cref="Error.Code"/> as the resource key.
    /// Falls back to <see cref="Error.DeveloperMessage"/> if no resource is found.
    /// Applies <see cref="string.Format(string, object[])"/> with <see cref="Error.Parameters"/> when present.
    /// </summary>
    string this[Error error] { get; }
}
