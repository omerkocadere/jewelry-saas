namespace KuyumSmart.Application.AiStudio.Studio.Download;

/// <summary>
/// Guards the export request. Only an asset id to check now that the export is a single fixed size — a
/// non-positive id is a malformed request, answered 400 here rather than reaching the handler and coming
/// back as a "not found" that misdescribes what went wrong.
/// </summary>
public sealed class DownloadAiStudioAssetQueryValidator : AbstractValidator<DownloadAiStudioAssetQuery>
{
    public DownloadAiStudioAssetQueryValidator()
    {
        RuleFor(x => x.AssetId).GreaterThan(0);
    }
}
