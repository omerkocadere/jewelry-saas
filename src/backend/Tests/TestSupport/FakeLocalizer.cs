using KuyumSmart.Application.Common.Interfaces.Localization;
using KuyumSmart.Domain.Common;

namespace KuyumSmart.Tests.TestSupport;

/// <summary>
/// Localizer stub that echoes the resource key back. Validator tests can then assert on the exact
/// key a rule emits, without loading the real JSON resource files.
/// </summary>
internal sealed class FakeLocalizer : ILocalizer
{
    public string this[Error error] => error.DeveloperMessage;
    public string this[string key, string fallback] => key;
    public string this[string key] => key;
    public string Format(string key, params ReadOnlySpan<object?> args) => key;
}
