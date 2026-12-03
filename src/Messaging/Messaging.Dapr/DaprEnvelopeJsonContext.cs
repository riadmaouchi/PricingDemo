using System.Text.Json;
using System.Text.Json.Serialization;

namespace Messaging.Dapr;

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(DaprMessageEnvelope))]
public sealed partial class DaprEnvelopeJsonContext : JsonSerializerContext;
