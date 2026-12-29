using System.Reflection;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Schema;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Instruments.Contracts;
using MarketData.Contracts;
using PricingParameters.Contracts;
using Quoting.Contracts;
using RequestHistory.Contracts;

namespace Messaging.Tests;

public sealed class MessageContractsTests
{
    private static readonly IReadOnlyDictionary<Topic, Type> MessagesByTopic = new Dictionary<Topic, Type>
    {
        [InstrumentsTopics.OptionChainListed] = typeof(OptionChainListed),
        [InstrumentsTopics.OptionChainRevised] = typeof(OptionChainRevised),
        [MarketDataTopics.VenueSpotTicks] = typeof(VenueSpotTick),
        [MarketDataTopics.VenueTradedVolume] = typeof(VenueTradedSecond),
        [MarketDataTopics.OptionChainQuotes] = typeof(OptionChainQuotesTick),
        [PricingParametersTopics.UnderlyingPricingParametersChanged] = typeof(UnderlyingPricingParametersChanged),
        [QuotingTopics.TradesExecuted] = typeof(TradeExecuted),
        [QuotingTopics.RequestsSettled] = typeof(QuoteRequestSettled),
        [DeskDecisionTopics.DecisionsTaken] = typeof(DeskDecisionTaken),
    };

    private static readonly JsonSerializerOptions Readable = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    [Fact]
    public async Task The_published_document_describes_the_messages_as_they_are()
    {
        var published = Path.Combine(RepositoryRoot(), "api", "messages.json");
        var current = PublishedDocument().ToJsonString(Readable) + "\n";
        if (Environment.GetEnvironmentVariable("UPDATE_MESSAGE_CONTRACTS") == "1")
        {
            await File.WriteAllTextAsync(published, current, TestContext.Current.CancellationToken);
        }

        (await File.ReadAllTextAsync(published, TestContext.Current.CancellationToken)).ReplaceLineEndings("\n").ShouldBe(
            current,
            "the message contracts are out of date: UPDATE_MESSAGE_CONTRACTS=1 dotnet test tests/Messaging.Tests -- --filter-class \"*MessageContractsTests\"");
    }

    [Fact]
    public void Every_topic_of_every_context_is_described()
    {
        var topics = MessagesByTopic.Values
            .Select(message => message.Assembly)
            .Distinct()
            .SelectMany(contracts => contracts.GetExportedTypes())
            .SelectMany(type => type.GetFields(BindingFlags.Public | BindingFlags.Static))
            .Where(field => field.FieldType == typeof(Topic))
            .Select(field => (Topic)field.GetValue(null)!);

        topics.ShouldBe(MessagesByTopic.Keys, ignoreOrder: true);
    }

    [Fact]
    public void Every_context_publishing_messages_is_described()
    {
        var publishing = Directory.EnumerateFiles(Path.Combine(RepositoryRoot(), "src"), "*.cs", SearchOption.AllDirectories)
            .Where(path => Path.GetRelativePath(RepositoryRoot(), path).Split(Path.DirectorySeparatorChar) is [_, _, var project, ..] && project.EndsWith(".Contracts", StringComparison.Ordinal))
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(path => File.ReadAllText(path).Contains("static readonly Topic ", StringComparison.Ordinal))
            .Select(path => Path.GetRelativePath(RepositoryRoot(), path).Split(Path.DirectorySeparatorChar)[2])
            .Distinct();

        publishing.ShouldBe(MessagesByTopic.Values.Select(message => message.Assembly.GetName().Name!).Distinct(), ignoreOrder: true);
    }

    private static JsonObject PublishedDocument() =>
        new(MessagesByTopic.OrderBy(message => message.Key.Name, StringComparer.Ordinal).Select(message => KeyValuePair.Create<string, JsonNode?>(
            message.Key.Name,
            new JsonObject
            {
                ["message"] = message.Value.Name,
                ["delivery"] = message.Key.Guarantee.ToString(),
                ["format"] = message.Key.Format.ToString(),
                ["schema"] = AsWritten(message.Key.Format).GetJsonSchemaAsNode(message.Value, new JsonSchemaExporterOptions { TreatNullObliviousAsNonNullable = true }),
            })));

    private static JsonSerializerOptions AsWritten(PayloadFormat format) =>
        new(JsonSerializerDefaults.Web)
        {
            PropertyNamingPolicy = format == PayloadFormat.Json ? JsonNamingPolicy.CamelCase : null,
            RespectNullableAnnotations = true,
            RespectRequiredConstructorParameters = true,
            Converters = { new JsonStringEnumConverter() },
            TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
        };

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "PricingDemo.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("The tests do not run inside the repository.");
    }
}
