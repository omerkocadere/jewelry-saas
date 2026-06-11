using System.Text.Json;

namespace KuyumSmart.Application.Common;

// Shared serializer options. Using a single instance avoids repeated allocations across handlers.
internal static class JsonDefaults
{
    public static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
}
