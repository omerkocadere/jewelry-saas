namespace KuyumSmart.Application.Products.Common;

/// <summary>
/// The fiş a sold piece went out on — enough to name it and to reach it.
/// </summary>
/// <remarks>
/// <para><b>Custody, not money.</b> This says which document holds the piece; it says nothing about
/// what the shop made on it, which is <see cref="ProductSaleOutcomeDto"/>'s job and is withheld from
/// anyone who may not see the shop's earnings. A document number is not a cost and cannot be turned
/// back into one, so this travels to every role — which is the point: the seller who may revert a
/// sale is precisely the one who has to be told that this one is not theirs to revert.</para>
///
/// <para><b>Null means the piece went out loose</b> — the quick sale on the product screen, where the
/// product row is the entire record and "Müsait Yap" is the whole undo.</para>
/// </remarks>
public sealed record SaleDocumentRefDto(int DocumentId, string DocumentNo);
