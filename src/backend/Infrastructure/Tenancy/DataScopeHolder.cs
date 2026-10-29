using KuyumSmart.Application.Common.Interfaces.Tenancy;
using KuyumSmart.Application.Common.Tenancy;

namespace KuyumSmart.Infrastructure.Tenancy;

/// <summary>The <see cref="IDataScope"/> of one DI scope: set once, frozen at its first read.</summary>
/// <remarks>
/// <para>Scoped. <c>DataScopeMiddleware</c> sets a request's from its principal; <see cref="DataScopeRunner"/> sets a
/// child scope's before its work runs. Nothing else sets one.</para>
///
/// <para><b>Why it freezes.</b> A query filtered by one scope and the next by another would be a unit of work that
/// read two shops' rows. So a second, different value throws, and so does any value once the scope has been read:
/// whoever read it acted on what it was then. Setting the same value again changes nothing and is allowed.</para>
///
/// <para>Read while unset it answers <see cref="DataScope.None"/>.</para>
/// </remarks>
public sealed class DataScopeHolder : IDataScope
{
    private DataScope? _scope;
    private bool _read;

    public DataScope Current
    {
        get
        {
            _read = true;
            return _scope ?? DataScope.None;
        }
    }

    /// <exception cref="InvalidOperationException">
    /// A different scope is already set, or the scope was read before this set it.
    /// </exception>
    public void Set(DataScope scope)
    {
        if (_scope is { } current)
        {
            if (current == scope)
                return;

            throw new InvalidOperationException($"The data scope is already {current}; it cannot become {scope}.");
        }

        if (_read)
            throw new InvalidOperationException(
                $"The data scope was read before it was set; it cannot become {scope}."
            );

        _scope = scope;
    }
}
