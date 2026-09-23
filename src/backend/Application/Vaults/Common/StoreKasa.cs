using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Vaults.Common;

/// <summary>
/// The kasa a store is opened with — see <see cref="Vault.IsStoreDefault"/>.
/// </summary>
/// <remarks>
/// <para><b>Opened with the store, in the same save.</b> Two doors create a store — the admin's store
/// screen and tenant provisioning — and a store that exists for one request without its kasa is a
/// store whose counter has nowhere to put the first lira. Both call here, so neither can be the one
/// that forgot.</para>
///
/// <para><b>Named after the store</b> — "Avcılar Kasası" — because vault names are unique across the
/// tenant, and a second branch's "Mağaza Kasası" would collide with the first. The shop can rename it
/// afterwards like any drawer.</para>
/// </remarks>
internal static class StoreKasa
{
    /// <summary>The translated template the name is built from, with <c>{0}</c> for the store.</summary>
    public const string NameKey = "Vault.StoreDefaultName";

    /// <summary>What <c>Vaults.Name</c> holds — <c>VaultConfiguration</c> and <c>VaultCardRules</c>.</summary>
    public const int MaxNameLength = 100;

    /// <summary>
    /// Opens the kasa for a store being created in this unit of work, in a tenant that already has
    /// vaults.
    /// </summary>
    /// <remarks>
    /// The name is checked against the tenant's vaults one candidate at a time, by the database: its
    /// collation is what the unique index compares with, so asking it is the only check that cannot
    /// disagree with the index. The first candidate is free in all but a shop that hand-named a drawer
    /// after the branch, so this is one query.
    /// </remarks>
    public static async Task<Vault> OpenAsync(
        IApplicationDbContext context,
        ILocalizer localizer,
        Store store,
        CancellationToken cancellationToken
    )
    {
        var wanted = NameFor(localizer[NameKey], store.Name);
        var name = wanted;
        var taken = 1;

        while (await context.Vaults.OfAnyKind().AnyAsync(v => v.Name == name, cancellationToken))
            name = Numbered(wanted, ++taken);

        var kasa = Vault.OpenStoreDefault(store, name);
        context.Vaults.Add(kasa);

        return kasa;
    }

    /// <summary>Opens the kasa for the first store of a tenant being provisioned.</summary>
    /// <remarks>
    /// No name check, and not for lack of care: the tenant was created moments ago and has no vaults
    /// to collide with. Asking would be worse than useless — provisioning runs as a SuperAdmin or an
    /// anonymous registrant, with no tenant for the global filter to scope by, so the check would read
    /// every other shop's drawer names.
    /// </remarks>
    public static Vault OpenInNewTenant(IApplicationDbContext context, ILocalizer localizer, Store store)
    {
        var kasa = Vault.OpenStoreDefault(store, NameFor(localizer[NameKey], store.Name));
        context.Vaults.Add(kasa);

        return kasa;
    }

    /// <summary>
    /// The store's name in the template, cut so the whole fits the column — a store name may run to
    /// 200 characters and a vault name to 100.
    /// </summary>
    internal static string NameFor(string template, string storeName)
    {
        var room = MaxNameLength - (template.Length - "{0}".Length);
        var store = storeName.Length > room ? storeName[..room].TrimEnd() : storeName;

        return string.Format(template, store);
    }

    /// <summary>"Avcılar Kasası (2)", shortened first if the number would push it past the column.</summary>
    internal static string Numbered(string wanted, int n)
    {
        var suffix = $" ({n})";
        var room = MaxNameLength - suffix.Length;

        return (wanted.Length > room ? wanted[..room].TrimEnd() : wanted) + suffix;
    }
}
