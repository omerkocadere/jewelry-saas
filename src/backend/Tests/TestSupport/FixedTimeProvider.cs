namespace KuyumSmart.Tests.TestSupport;

/// <summary>A <see cref="TimeProvider"/> stopped at one instant.</summary>
/// <remarks>
/// Hand-written rather than pulled from <c>Microsoft.Extensions.TimeProvider.Testing</c>: the tests
/// that need a clock need it to hold still and nothing else, and a package earns its place by doing
/// more than four lines would.
/// </remarks>
internal sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now;
}
