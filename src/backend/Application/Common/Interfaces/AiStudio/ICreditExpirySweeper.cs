namespace KuyumSmart.Application.Common.Interfaces.AiStudio;

/// <summary>
/// Forfeits credits whose lot has passed its validity window.
/// Implemented by Infrastructure; invoked by the Hangfire recurring job registered in the API layer.
/// Kept in Application so the API layer depends only on Application, not Infrastructure directly.
/// </summary>
public interface ICreditExpirySweeper
{
    Task SweepAsync(CancellationToken cancellationToken);
}
