using KuyumSmart.Application.Tenants.Common;
using KuyumSmart.Domain.Tenants;

namespace KuyumSmart.Application.Tenants;

/// <summary>
/// Mapster configuration for Tenant entity mapping.
/// </summary>
public class TenantMappingConfig : IRegister
{
    public void Register(TypeAdapterConfig config)
    {
        config.NewConfig<Tenant, TenantDto>();
    }
}
