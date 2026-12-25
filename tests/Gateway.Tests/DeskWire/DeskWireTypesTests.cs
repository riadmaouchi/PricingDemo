using System.Text.Json;
using Gateway.OptionChainStreaming;
using Gateway.QuoteRequests;
using MessagePack;
using Microsoft.AspNetCore.SignalR;

namespace Gateway.Tests.DeskWire;

public sealed class DeskWireTypesTests
{
    private static readonly string GeneratedFile = Path.Combine(RepositoryRoot(), "web", "packages", "desk-kit", "src", "wire", "deskWire.generated.ts");

    [Fact]
    public void The_desk_reads_the_gateway_messages_through_types_generated_from_them()
    {
        var generated = DeskWireTypeScript.Of(typeof(OptionChainHub), typeof(QuoteRequestHub));
        if (Environment.GetEnvironmentVariable("UPDATE_DESK_WIRE") == "1")
        {
            File.WriteAllText(GeneratedFile, generated);
        }

        File.Exists(GeneratedFile).ShouldBeTrue($"{GeneratedFile} is missing");
        File.ReadAllText(GeneratedFile).ShouldBe(
            generated,
            "the desk wire types are out of date: UPDATE_DESK_WIRE=1 dotnet test tests/Gateway.Tests -- --filter-class \"*DeskWireTypesTests\"");
    }

    [Fact]
    public void Nullable_values_arrays_enumerations_and_long_signatures_keep_their_desk_form()
    {
        var generated = DeskWireTypeScript.Of(typeof(OptionChainHub), typeof(QuoteRequestHub));

        generated.ShouldContain("export type TraderBoardMessageKind = \"Snapshot\" | \"Delta\";");
        generated.ShouldContain("  Measures: number[][];");
        generated.ShouldContain("  VenueNames: string[] | null;");
        generated.ShouldContain("  ValidUntilUnixMilliseconds: number | null;");
        generated.ShouldContain("  Accept: (requestId: string, quoteVersion: number, side: string, seenPrice: string | null) => QuoteAcceptanceMessage;");
        generated.ShouldContain("  Cancel: (requestId: string) => void;");
        generated.ShouldContain("  WatchBlotter: () => BlotterChangesMessage;");
        generated.ShouldContain("  Changed: QuoteStreamMessage[];");
        generated.ShouldContain("  RequestStream: (\n    optionId: string,\n");
        generated.ShouldNotContain("cancellationToken");
    }

    public static TheoryData<object> MessagesSentToTheDesk() =>
    [
        new TraderBoardMessage(
            TraderBoardMessageKind.Snapshot, 3, 0, "BTC", "2026-12-25", 1, 90_000, 1, 7, 0.55, 90_100, false, false,
            new OptionChainComposition(["call"], [true], [90_000]), ["TheoreticalValue"], [0], [[1_250]], ["deribit"]),
        new VenueHealthMessage("deribit", 90_000, 1, true, null, 12, false),
        new DeskQuotingMessage(true, 1, "trader", "venue outage", [new DeskExposureMessage("BTC", "-90000", "-180")], "-180", "5000000", "250000"),
        new QuoteAcceptanceMessage(false, "QuoteExpired", null, null),
    ];

    [Theory]
    [MemberData(nameof(MessagesSentToTheDesk))]
    public void The_generated_types_name_exactly_what_the_hub_protocol_sends(object message)
    {
        var generated = DeskWireTypeScript.Of(typeof(OptionChainHub), typeof(QuoteRequestHub));
        var options = new MessagePackHubProtocolOptions().SerializerOptions;

        var sent = JsonDocument.Parse(MessagePackSerializer.ConvertToJson(MessagePackSerializer.Serialize(message.GetType(), message, options, TestContext.Current.CancellationToken), options, TestContext.Current.CancellationToken));

        sent.RootElement.EnumerateObject().Select(property => property.Name).ShouldBe(PropertiesDeclaredFor(generated, message.GetType().Name));
        if (message is TraderBoardMessage)
        {
            sent.RootElement.GetProperty("Kind").GetString().ShouldBe("Snapshot");
            sent.RootElement.GetProperty("Composition").EnumerateObject().Select(property => property.Name)
                .ShouldBe(PropertiesDeclaredFor(generated, nameof(OptionChainComposition)));
        }
    }

    private static IEnumerable<string> PropertiesDeclaredFor(string generated, string typeName) =>
        generated[(generated.IndexOf($"export type {typeName} = {{\n", StringComparison.Ordinal) + $"export type {typeName} = {{\n".Length)..]
            .Split("\n")
            .TakeWhile(line => line != "};")
            .Select(line => line.Trim().Split(':')[0]);

    internal static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "PricingDemo.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new DirectoryNotFoundException("PricingDemo.slnx not found above the test binaries.");
    }
}
