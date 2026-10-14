namespace KuyumSmart.Domain.Compliance;

public static class IdentificationErrors
{
    public static Error Required(IdentificationDemand demand) =>
        Error.Conflict(
            "Identification.Required",
            "This transaction needs the customer's identity and signature first."
        ) with
        {
            Extensions = new Dictionary<string, object?> { ["identification"] = demand },
        };

    public static Error LinkedQuestion(IdentificationDemand demand) =>
        Error.Conflict(
            "Identification.LinkedQuestion",
            "Together with the customer's earlier transactions this reaches the identification threshold: say whether they are linked."
        ) with
        {
            Extensions = new Dictionary<string, object?> { ["identification"] = demand },
        };

    public static Error VerificationUnusable(IdentificationDemand demand) =>
        Error.Conflict(
            "Identification.VerificationUnusable",
            "The identification taken cannot be used for this transaction; take it again."
        ) with
        {
            Extensions = new Dictionary<string, object?> { ["identification"] = demand },
        };

    public static Error VerificationNotFound(int id) =>
        Error.NotFound("Identification.Verification.NotFound", "Identification record {0} was not found.", id);

    public static readonly Error TypeMismatch = Error.Conflict(
        "Identification.TypeMismatch",
        "The card is not of the type the form was filled for."
    );

    public static readonly Error CustomerRequired = Error.Conflict(
        "Identification.CustomerRequired",
        "A transaction of this amount must name the customer."
    );
}
