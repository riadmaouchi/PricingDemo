using System.Text.Json;
using System.Text.Json.Serialization;
using Instruments.Contracts;
using PricingParameters.Contracts;
using Quoting.Contracts;
using RequestHistory.Contracts;

namespace Messaging.Tests;

public sealed class DurableEventWireCompatibilityTests
{
    private static readonly JsonSerializerOptions PreviousReplicas = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    private static readonly DateTimeOffset At = new(2026, 12, 1, 14, 30, 0, 125, TimeSpan.FromHours(1));

    private readonly JsonMessageSerializer serializer = new([InstrumentsMessagesJsonContext.Default, PricingParametersMessagesJsonContext.Default, QuotingMessagesJsonContext.Default, DeskDecisionMessagesJsonContext.Default]);

    private static readonly OptionChainListed Listed = new("BTC", new DateOnly(2026, 12, 25), 214, At);
    private static readonly OptionChainRevised Revised = new("ETH", new DateOnly(2027, 3, 26), 4, 3, 2, 1, At);
    private static readonly UnderlyingPricingParametersChanged ParametersChanged = new(new UnderlyingPricingParametersDescription("BTC", 0.5512, 0.0425, 0.0, 18, At));

    private static readonly TradeExecuted Trade = new(
        Guid.Parse("0197e2b1-1c2d-7a3b-9c4d-5e6f7a8b9c0d"),
        Guid.Parse("0197e2b1-0000-7000-8000-000000000001"),
        "client-7",
        Guid.Parse("0197e2b1-0000-7000-8000-000000000002"),
        "BTC",
        new DateOnly(2026, 12, 25),
        60_000m,
        "Call",
        "Buy",
        2.5m,
        0.0425m,
        12,
        At);

    private void IsWrittenAsBeforeAndReadBack<TEvent>(TEvent businessEvent)
    {
        var written = serializer.Serialize(businessEvent);

        System.Text.Encoding.UTF8.GetString(written).ShouldBe(JsonSerializer.Serialize(businessEvent, PreviousReplicas));
        serializer.Deserialize<TEvent>(JsonSerializer.SerializeToUtf8Bytes(businessEvent, PreviousReplicas)).ShouldBe(businessEvent);
    }

    [Fact]
    public void A_listed_chain_is_written_as_before_and_read_back() => IsWrittenAsBeforeAndReadBack(Listed);

    [Fact]
    public void A_revised_chain_is_written_as_before_and_read_back() => IsWrittenAsBeforeAndReadBack(Revised);

    [Fact]
    public void Changed_parameters_are_written_as_before_and_read_back() => IsWrittenAsBeforeAndReadBack(ParametersChanged);

    [Fact]
    public void An_executed_trade_is_written_as_before_and_read_back() => IsWrittenAsBeforeAndReadBack(Trade);

    [Fact]
    public void A_decision_of_the_desk_is_written_and_read_back() =>
        IsWrittenAsBeforeAndReadBack(new DeskDecisionTaken(Guid.Parse("0197e2b1-0000-7000-8000-000000000003"), At, "alice", "ExpiryParametersHeld", "BTC", new DateOnly(2027, 1, 1), "as the underlying", "volatility 0.65", null));

    [Fact]
    public void A_message_no_contract_declares_is_refused_with_the_registration_to_add() =>
        Should.Throw<InvalidOperationException>(() => serializer.Serialize(new UndeclaredEvent())).Message.ShouldContain("AddMessageContracts");

    private sealed class UndeclaredEvent;
}
