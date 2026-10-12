namespace KuyumSmart.Domain.Compliance;

public static class ComplianceErrors
{
    /// <summary>
    /// What the counter is told when a screening holds a transaction. Neutral on purpose — the code and the sentence
    /// reach a seller's browser, and saying why would tell the customer standing there (5549 md. 4/2, Tedbirler md. 29).
    /// </summary>
    public static readonly Error ApprovalRequired = Error.Conflict(
        "Approval.Required",
        "This transaction needs the owner's approval."
    );

    public static Error MatchNotFound(int id) =>
        Error.NotFound("Compliance.Match.NotFound", "Review {0} was not found.", id);

    public static readonly Error MatchAlreadyDecided = Error.Conflict(
        "Compliance.Match.AlreadyDecided",
        "This review has already been decided."
    );

    public static readonly Error MatchSuperseded = Error.Conflict(
        "Compliance.Match.Superseded",
        "This review no longer applies: the card or the list entry has changed since."
    );

    public static readonly Error NotWhileImpersonating = Error.Forbidden(
        "Compliance.Review.Impersonating",
        "Reviews cannot be opened in an impersonated session."
    );
}
