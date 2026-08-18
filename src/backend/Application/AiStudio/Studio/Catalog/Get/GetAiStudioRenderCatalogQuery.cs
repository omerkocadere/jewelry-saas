using KuyumSmart.Application.AiStudio.Studio.Catalog.Common;
using KuyumSmart.Domain.AiStudio.Studio;

namespace KuyumSmart.Application.AiStudio.Studio.Catalog.Get;

/// <summary>
/// Returns the create flow's request catalog: the publishing channels (aspect/size, tier, per-variation credit
/// cost) plus the variation bounds the create validator enforces. Static per deployment, identical for every
/// tenant, and served from the in-memory <see cref="AiStudioChannels"/> table plus configuration — no DB
/// access, so it is neither tenant-scoped nor cached.
/// </summary>
public sealed record GetAiStudioRenderCatalogQuery : IQuery<AiStudioRenderCatalogDto>;

internal sealed class GetAiStudioRenderCatalogQueryHandler(IOptions<AiStudioRenderOptions> renderOptions)
    : IQueryHandler<GetAiStudioRenderCatalogQuery, AiStudioRenderCatalogDto>
{
    public Task<Result<AiStudioRenderCatalogDto>> Handle(
        GetAiStudioRenderCatalogQuery request,
        CancellationToken cancellationToken
    )
    {
        // Every channel. The catalog is not only the picker's menu — it is also how the client resolves an
        // EXISTING asset's shape and cost (an iterate-edit inherits them from its source), so a channel missing
        // here would price that edit at zero.
        var catalog = new AiStudioRenderCatalogDto
        {
            Channels =
            [
                .. AiStudioChannels.All.Select(d => new AiStudioChannelDto
                {
                    Channel = d.Channel,
                    Width = d.Width,
                    Height = d.Height,
                    Tier = d.Tier,
                    CreditCost = d.CreditCost,
                }),
            ],
            MinVariations = renderOptions.Value.MinVariationsPerJob,
            MaxVariations = AiStudioChannels.MaxVariationsPerJob,
        };

        return Task.FromResult(Result.Success(catalog));
    }
}
