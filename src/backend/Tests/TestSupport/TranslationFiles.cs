using System.Reflection;
using System.Text.Json;
using KuyumSmart.Domain.Common;

namespace KuyumSmart.Tests.TestSupport;

/// <summary>
/// Reads the shipped <c>AppTranslations.{lang}.json</c> files and enumerates every <see cref="Error"/> the Domain
/// can produce, so tests can assert the two against each other.
/// </summary>
internal static class TranslationFiles
{
    internal static readonly string[] Languages = ["tr", "en", "de"];

    /// <summary>Walks up from the test assembly to the repo root — the one directory holding
    /// <c>src/backend/Api</c> — so the path survives whatever bin/Debug/net10.0 depth the runner uses.</summary>
    private static string RepoRoot
    {
        get
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "backend", "Api")))
                dir = dir.Parent;

            return dir?.FullName ?? throw new DirectoryNotFoundException("Could not locate the repository root.");
        }
    }

    internal static Dictionary<string, string> Load(string language)
    {
        var path = Path.Combine(
            RepoRoot,
            "src",
            "backend",
            "Api",
            "Resources",
            "Localization",
            $"AppTranslations.{language}.json"
        );

        if (!File.Exists(path))
            throw new FileNotFoundException($"Missing translation file: {path}", path);

        return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path))!;
    }

    /// <summary>
    /// Every error code declared by any <c>*Errors</c> static class in the Domain — both the static readonly
    /// fields and the factory methods, which are invoked with throwaway arguments purely to read their code.
    /// <para>Reflection rather than a hand-kept list, because a list still passes on the day someone adds an error
    /// and forgets its translation — which is the exact failure these tests exist to catch.</para>
    /// </summary>
    internal static IEnumerable<(string Code, string Declarer)> AllErrorCodes()
    {
        const BindingFlags flags = BindingFlags.Public | BindingFlags.Static;

        // Static classes compile to abstract + sealed.
        var errorClasses = typeof(Error)
            .Assembly.GetTypes()
            .Where(type => type is { IsAbstract: true, IsSealed: true } && type.Name.EndsWith("Errors"));

        foreach (var type in errorClasses)
        {
            foreach (var field in type.GetFields(flags).Where(f => f.FieldType == typeof(Error)))
                yield return (((Error)field.GetValue(null)!).Code, type.Name);

            foreach (var method in type.GetMethods(flags).Where(m => m.ReturnType == typeof(Error)))
                yield return (((Error)method.Invoke(null, StubArgumentsFor(method))!).Code, type.Name);
        }
    }

    /// <summary>
    /// Placeholder arguments — only the resulting <c>Code</c> is read, never the interpolated message. They must
    /// still be non-null wherever the factory dereferences them: several build their message eagerly (e.g.
    /// <c>TransferRequestErrors.ProductsAlreadyInPendingTransfer</c> calls <c>string.Join</c> on its argument), so
    /// a blanket null makes the reflection throw rather than report a missing translation.
    /// </summary>
    private static object?[] StubArgumentsFor(MethodInfo method) =>
        [.. method.GetParameters().Select(parameter => StubFor(parameter.ParameterType))];

    private static object? StubFor(Type type)
    {
        if (type == typeof(string))
            return "x";

        if (type.IsValueType)
            return Activator.CreateInstance(type);

        if (type.IsArray)
            return Array.CreateInstance(type.GetElementType()!, 0);

        // IEnumerable<T>, IReadOnlyList<T>, ICollection<T> … — an empty T[] satisfies them all.
        if (type.IsGenericType && Array.CreateInstance(type.GetGenericArguments()[0], 0) is var empty && type.IsInstanceOfType(empty))
            return empty;

        return null;
    }
}
