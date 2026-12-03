using System.Text.Json;
using System.Text.Json.Serialization;

namespace Quoting.Contracts;

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, UseStringEnumConverter = true)]
[JsonSerializable(typeof(TradeExecuted))]
public sealed partial class QuotingMessagesJsonContext : JsonSerializerContext;
