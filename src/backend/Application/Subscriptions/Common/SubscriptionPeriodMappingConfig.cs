using KuyumSmart.Domain.SubscriptionPeriods;
using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Application.Subscriptions.Common;

public sealed class SubscriptionPeriodMappingConfig : IRegister
{
    public void Register(TypeAdapterConfig config)
    {
        // The period stores the plan's modules as one flags value; the wire carries them as a list of names — see
        // TenantModulesExtensions for why.
        config
            .NewConfig<SubscriptionPeriod, SubscriptionPeriodDto>()
            .Map(dest => dest.EnabledModulesSnapshot, src => src.EnabledModulesSnapshot.Split());
    }
}
