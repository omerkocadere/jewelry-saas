namespace KuyumSmart.Domain.AiStudio.Studio.Scenes;

/// <summary>
/// Domain errors for the AI Studio scene catalog.
/// Pattern: {Entity}.{Feature}.{ErrorType}. DeveloperMessage is English (localized via AppTranslations by Code).
/// </summary>
public static class SceneFamilyErrors
{
    public static Error NotFound(int id) =>
        Error.NotFound("SceneFamily.Get.NotFound", "AI Studio scene with ID {0} was not found.", id);

    public static Error DuplicateKey(string key) =>
        Error.Conflict("SceneFamily.Create.DuplicateKey", "A scene with key '{0}' already exists.", key);
}
