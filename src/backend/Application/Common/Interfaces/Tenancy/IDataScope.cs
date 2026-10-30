using KuyumSmart.Application.Common.Tenancy;

namespace KuyumSmart.Application.Common.Interfaces.Tenancy;

/// <summary>The <see cref="DataScope"/> of the unit of work this DI scope belongs to.</summary>
/// <remarks>
/// Set once, by the request pipeline or by <see cref="IDataScopeRunner"/>, and fixed from then on: what a query filtered
/// by must be what the next one filters by. Read before it is set, it throws.
/// </remarks>
public interface IDataScope
{
    DataScope Current { get; }
}
