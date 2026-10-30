namespace KuyumSmart.Domain.Compliance;

/// <summary>Which way a transaction moved value, from the tenant's side — what "the same kind" means for linking.</summary>
public enum TransactionSide
{
    /// <summary>The tenant handed over more than it took: a sale, a payment out.</summary>
    Gave = 1,

    /// <summary>The tenant took more than it handed over: scrap bought, a collection.</summary>
    Received = 2,
}
