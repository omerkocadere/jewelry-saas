using System.Text.Json;

namespace KuyumSmart.Application.Common;

// Shared serializer options. Using a single instance avoids repeated allocations across handlers and layers
// (Application AND Infrastructure — e.g. CreativeSetPlanner's planner-payload parsing).
public static class JsonDefaults
{
    public static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
}
