namespace KuyumSmart.Domain.AiStudio.Studio.Directions;

public static class CreativeDirectionErrors
{
    public static Error NotFound(string key) =>
        Error.NotFound("AiStudio.Direction.NotFound", "Creative direction '{0}' was not found.", key);

    public static readonly Error Inactive =
        Error.Conflict("AiStudio.Direction.Inactive", "This creative direction is not active.");

    public static Error DuplicateKey(string key) =>
        Error.Conflict("AiStudio.Direction.DuplicateKey", "A creative direction with key '{0}' already exists.", key);
}
