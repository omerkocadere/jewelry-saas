namespace KuyumSmart.Domain.AiStudio.Studio.Presets;

/// <summary>
/// Domain errors for the AI Studio preset catalog.
/// Pattern: {Entity}.{Feature}.{ErrorType}. DeveloperMessage is English (localized via AppTranslations by Code).
/// </summary>
public static class PresetErrors
{
    public static Error NotFound(int id) =>
        Error.NotFound("AiStudioPreset.Get.NotFound", "AI Studio preset with ID {0} was not found.", id);

    public static Error DuplicateKey(string key) =>
        Error.Conflict("AiStudioPreset.Create.DuplicateKey", "A preset with key '{0}' already exists.", key);
}
