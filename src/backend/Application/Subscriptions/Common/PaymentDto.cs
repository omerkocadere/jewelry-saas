using System.Text.Json.Serialization;
using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Application.Subscriptions.Common;

public sealed record PaymentDto
{
    public required decimal Amount { get; init; }
    public required DateTimeOffset PaidAt { get; init; }
    public required PaymentMethod PaymentMethod { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? TransactionReference { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Notes { get; init; }
}
