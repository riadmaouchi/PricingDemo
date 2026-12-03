using System.Text.Json;
using System.Text.Json.Serialization;

namespace Instruments.Contracts;

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, UseStringEnumConverter = true)]
[JsonSerializable(typeof(OptionChainListed))]
[JsonSerializable(typeof(OptionChainRevised))]
public sealed partial class InstrumentsMessagesJsonContext : JsonSerializerContext;
