using Microsoft.Extensions.Options;

namespace KuyumSmart.Tests.TestSupport;

/// <summary>
/// An <see cref="IOptionsMonitor{T}"/> over one fixed value, for the many production types that read their
/// configuration live through a monitor so it can hot-reload. Tests never exercise the reload, so a monitor that
/// simply hands back the value it was given is the whole requirement.
/// </summary>
/// <remarks>Generic on purpose: it had been re-declared as a private nested class in four separate test files,
/// each hard-coded to <c>AiStudioOptions</c>.</remarks>
internal sealed class StaticOptionsMonitor<T>(T value) : IOptionsMonitor<T>
{
    public T CurrentValue { get; } = value;

    public T Get(string? name) => CurrentValue;

    public IDisposable? OnChange(Action<T, string?> listener) => null;
}
