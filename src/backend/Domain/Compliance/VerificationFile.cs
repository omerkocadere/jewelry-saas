namespace KuyumSmart.Domain.Compliance;

/// <summary>Which of the files an identification kept is asked for: the signature or the signed form's photo, or a photo of
/// the ID document's front or back (the last two only when the counter took them).</summary>
public enum VerificationFile
{
    Evidence = 1,
    DocumentFront = 2,
    DocumentBack = 3,
}
