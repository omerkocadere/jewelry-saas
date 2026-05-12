using System.Text.Json;
using System.Text.Json.Serialization;

namespace KuyumSmart.Api.Common;

/// <summary>
/// Replaces <see cref="JsonStringEnumConverter"/> globally.
/// Unknown strings deserialize to an out-of-range sentinel (int.MinValue cast) instead of
/// throwing BadHttpRequestException, so the request reaches the MediatR pipeline and
/// FluentValidation's IsInEnum() rule returns a structured 400.
/// </summary>
public sealed class LenientJsonStringEnumConverterFactory : JsonConverterFactory
{
    public override bool CanConvert(Type typeToConvert) => typeToConvert.IsEnum;

    public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options) =>
        (JsonConverter)Activator.CreateInstance(typeof(LenientEnumConverter<>).MakeGenericType(typeToConvert))!;
}

file sealed class LenientEnumConverter<T> : JsonConverter<T>
    where T : struct, Enum
{
    public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String)
        {
            var value = reader.GetString()!;
            return Enum.TryParse<T>(value, ignoreCase: true, out var parsed) ? parsed : (T)(object)int.MinValue;
        }

        if (reader.TokenType == JsonTokenType.Number && reader.TryGetInt32(out var number))
            return (T)(object)number;

        return default;
    }

    public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ToString());
}
