namespace KuyumSmart.Application.AiStudio.Studio.Download;

/// <summary>
/// Guards the export request: a positive asset id and a defined format. <c>IsInEnum</c> rejects an
/// out-of-range value (e.g. <c>?format=999</c>) with a 400 before the handler runs, so the export
/// switch only ever sees a mapped member.
/// </summary>
public sealed class DownloadAiStudioAssetQueryValidator : AbstractValidator<DownloadAiStudioAssetQuery>
{
    public DownloadAiStudioAssetQueryValidator()
    {
        RuleFor(x => x.AssetId).GreaterThan(0);
        RuleFor(x => x.Format).IsInEnum();
    }
}
