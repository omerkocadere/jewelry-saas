namespace KuyumSmart.Domain.Common;

/// <summary>What any paged list refuses, whatever it lists.</summary>
public static class ListErrors
{
    /// <summary>
    /// The list was asked for an order it does not offer: a column it does not sort by, a column the caller may
    /// not see, or a text that is not a sort at all.
    /// </summary>
    /// <remarks>
    /// One refusal for all three, on purpose. Telling "no such column" from "not for you" would say which
    /// columns the row has.
    /// </remarks>
    public static readonly Error SortNotOffered = Error.Validation(
        "List.SortNotOffered",
        "This list cannot be sorted that way."
    );
}
