using Microsoft.Extensions.Configuration;

namespace KuyumSmart.Infrastructure.Services.Background;

/// <summary>
/// Whether this process takes background work: Hangfire's queues, the recurring jobs and the sweeps. On by default. A
/// second process on the same database — the backend run on a developer's machine as Production, by Manage-KuyumSmart.ps1 —
/// turns it off with <c>BackgroundWork__Enabled=false</c>, or it would take the server's jobs with its own build and run
/// every sweep twice. What it enqueues still lands in the queue, for the server to run.
/// </summary>
internal static class BackgroundWork
{
    internal static bool IsEnabled(IConfiguration configuration) =>
        configuration.GetValue("BackgroundWork:Enabled", defaultValue: true);
}
