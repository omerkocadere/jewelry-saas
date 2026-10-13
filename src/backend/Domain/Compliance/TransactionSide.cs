namespace KuyumSmart.Domain.Compliance;

/// <summary>Which way a transaction moved value, from the shop's side — what "the same kind" means for linking.</summary>
public enum TransactionSide
{
    /// <summary>The shop handed over more than it took: a sale, a payment out.</summary>
    Gave = 1,

    /// <summary>The shop took more than it handed over: scrap bought, a collection.</summary>
    Received = 2,
}
