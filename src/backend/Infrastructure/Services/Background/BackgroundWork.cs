using Microsoft.Extensions.Configuration;

namespace KuyumSmart.Infrastructure.Services.Background;

/// <summary>
/// Whether this process takes background work: Hangfire's queues, the recurring jobs and the sweeps. On by default. A
/// second process on the same database — the backend run on a developer's machine as Production, by Manage-KuyumSmart.ps1 —
/// turns it off with <c>BackgroundWork__Enabled=false</c>, or it would take the server's jobs with its own build and run
/// every sweep twice. What it enqueues still lands in the queue, for the server to run.
/// </summary>
/// <remarks>
/// A blank value — an environment variable or app setting that exists but was left empty — is "not set", so the default
/// applies; the host would otherwise refuse to start over it. A value that is set but not a boolean ("flase") still stops
/// the start: guessing "on" there would run a second process's sweeps against the server's database.
/// </remarks>
internal static class BackgroundWork
{
    private const string Key = "BackgroundWork:Enabled";

    internal static bool IsEnabled(IConfiguration configuration) =>
        string.IsNullOrWhiteSpace(configuration[Key]) || configuration.GetValue<bool>(Key);
}
