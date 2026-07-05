namespace KuyumSmart.Infrastructure.Services.Common;

/// <summary>
/// The exception-classification gate every Result boundary in the codebase shares — a catch filter that
/// converts faults into failure <see cref="Result"/>s while letting genuine caller-cancellation propagate.
/// </summary>
public static class ResultBoundary
{
    /// <summary>
    /// True for any fault that should be converted to a failure <see cref="Result"/> rather than allowed to
    /// propagate — i.e. everything EXCEPT a cancellation actually requested by the caller's token. The
    /// subtlety this gate exists for: an SDK-internal timeout (an <see cref="HttpClient.Timeout"/>, the AWS
    /// SDK's own HTTP timeout) surfaces as a <see cref="TaskCanceledException"/> — which derives from
    /// <see cref="OperationCanceledException"/> — whose token is NOT the caller's. A bare
    /// <c>when (ex is not OperationCanceledException)</c> would therefore let a provider/storage-side timeout
    /// escape as if the caller had cancelled. That mis-classification matters downstream: the AI Studio job
    /// runner RE-QUEUES on caller cancellation (host shutdown) but FAILS + REFUNDS on a Result error, so a
    /// swallowed shutdown would wrongly kill (and refund) an in-flight job, and an escaped timeout would
    /// strand one. Checking <see cref="CancellationToken.IsCancellationRequested"/> keeps only genuine
    /// caller-cancellation propagating.
    /// </summary>
    public static bool IsFault(Exception ex, CancellationToken cancellationToken) =>
        ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested;
}
