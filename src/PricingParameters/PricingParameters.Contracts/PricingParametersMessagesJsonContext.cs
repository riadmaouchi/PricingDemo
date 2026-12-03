using System.Text.Json;
using System.Text.Json.Serialization;

namespace PricingParameters.Contracts;

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, UseStringEnumConverter = true)]
[JsonSerializable(typeof(UnderlyingPricingParametersChanged))]
public sealed partial class PricingParametersMessagesJsonContext : JsonSerializerContext;
