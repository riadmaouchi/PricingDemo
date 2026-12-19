using System.Text.Json;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using PricingParameters.Entities;

namespace PricingParameters.Adapters.Persistence;

public static class ExpiryHoldsColumn
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static readonly ValueConverter<IReadOnlyList<ExpiryPricingHold>, string> Converter = new(
        holds => JsonSerializer.Serialize(holds, Json),
        column => JsonSerializer.Deserialize<List<ExpiryPricingHold>>(column, Json) ?? new List<ExpiryPricingHold>());

    public static readonly ValueComparer<IReadOnlyList<ExpiryPricingHold>> Comparer = new(
        (left, right) => (left ?? Array.Empty<ExpiryPricingHold>()).SequenceEqual(right ?? Array.Empty<ExpiryPricingHold>()),
        holds => holds.Aggregate(0, (hash, hold) => HashCode.Combine(hash, hold)),
        holds => holds.ToList());
}
