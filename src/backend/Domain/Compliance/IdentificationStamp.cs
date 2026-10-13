namespace KuyumSmart.Domain.Compliance;

/// <summary>What a transaction records about its identification: its value in lira, its side, the threshold it was
/// judged against, the seller's answer about linked transactions, and the verification it used.</summary>
public readonly record struct IdentificationStamp(
    decimal AmountTry,
    TransactionSide Side,
    decimal ThresholdTry,
    LinkedAnswer? LinkedAnswer,
    int? VerificationId
);
