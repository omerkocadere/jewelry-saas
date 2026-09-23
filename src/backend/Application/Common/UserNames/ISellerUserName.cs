namespace KuyumSmart.Application.Common.UserNames;

/// <summary>
/// Marks a DTO that carries the sale-time seller snapshot, so <see cref="UserNameLookup.Enrich{T}"/>
/// fills its deleted flag alongside the audit pairs.
/// </summary>
/// <remarks>
/// Only the flag is resolved — never the name. <c>Product.SoldByUserFullName</c> is snapshotted by
/// <see cref="Domain.Products.Product.MarkSold"/> at the moment of sale, and overwriting it with the account's present name
/// would rewrite what the receipt said. This interface exists so the pairing is declared on the DTO
/// rather than re-typed as a loop in every handler that returns products: three of them did, and the
/// fourth would have been the one that forgot.
/// </remarks>
public interface ISellerUserName
{
    int? SoldByUserId { get; }
    bool SoldByUserIsDeleted { get; set; }
}
