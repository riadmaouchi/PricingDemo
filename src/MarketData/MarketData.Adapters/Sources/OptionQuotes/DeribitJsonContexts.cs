using System.Text.Json;
using System.Text.Json.Serialization;

namespace MarketData.Adapters.Sources.OptionQuotes;

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(DeribitInstrumentsResponse))]
[JsonSerializable(typeof(DeribitSummaryResponse))]
public sealed partial class DeribitHttpJsonContext : JsonSerializerContext;

[JsonSerializable(typeof(DeribitTicker))]
public sealed partial class DeribitStreamJsonContext : JsonSerializerContext;
