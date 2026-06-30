using KuyumSmart.Application.AiStudio.Studio.Channels.Common;
using KuyumSmart.Domain.AiStudio.Studio;

namespace KuyumSmart.Application.AiStudio.Studio.Channels.Get;

/// <summary>
/// Returns the publishing-channel catalog (aspect/size, tier, per-variation credit cost) for the create flow.
/// Static, identical for every tenant, and served straight from the in-memory <see cref="AiStudioChannels"/>
/// table — no DB access, so it is neither tenant-scoped nor cached.
/// </summary>
public sealed record GetAiStudioChannelsQuery : IQuery<IReadOnlyList<AiStudioChannelDto>>;

internal sealed class GetAiStudioChannelsQueryHandler
    : IQueryHandler<GetAiStudioChannelsQuery, IReadOnlyList<AiStudioChannelDto>>
{
    public Task<Result<IReadOnlyList<AiStudioChannelDto>>> Handle(
        GetAiStudioChannelsQuery request,
        CancellationToken cancellationToken
    )
    {
        IReadOnlyList<AiStudioChannelDto> dtos =
        [
            .. AiStudioChannels.All.Select(d => new AiStudioChannelDto
            {
                Channel = d.Channel,
                Width = d.Width,
                Height = d.Height,
                Tier = d.Tier,
                CreditCost = d.CreditCost,
            }),
        ];

        return Task.FromResult(Result.Success(dtos));
    }
}
