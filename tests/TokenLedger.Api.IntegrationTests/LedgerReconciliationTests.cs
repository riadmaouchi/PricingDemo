using System.Diagnostics.Metrics;
using Microsoft.Extensions.DependencyInjection;
using Positions.Contracts.Grpc;
using TokenLedger.Adapters;
using TokenLedger.Entities;
using TokenLedger.UseCases;

namespace TokenLedger.Api.IntegrationTests;

public sealed class LedgerReconciliationTests(TokenLedgerApiFactory factory) : IClassFixture<TokenLedgerApiFactory>, IAsyncLifetime
{
    private static readonly DateTimeOffset TwoHoursAgo = TestClock.Current.GetUtcNow().AddHours(-2);

    public ValueTask InitializeAsync()
    {
        factory.Positions.BookedTrades.Clear();
        return new(factory.ResetDatabaseAsync());
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private async Task<Guid> RegisterAsync(decimal quantity, decimal dollarsPerUnit)
    {
        var option = new DeliveredOption(Guid.NewGuid(), "SPX", DateOnly.FromDateTime(TwoHoursAgo.UtcDateTime).AddDays(30), 6_000m, DeliveredOption.Call);
        var settlement = TradeSettlement.WithTheDesk(Guid.NewGuid(), "client-1", true, option, quantity, dollarsPerUnit, TwoHoursAgo);
        await using var scope = factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ITradeSettlements>().RegisterAsync(settlement, TestContext.Current.CancellationToken);
        return settlement.TradeId;
    }

    private void Book(Guid tradeId, string deskQuantity, string price) =>
        factory.Positions.BookedTrades.Add(new StreamBookedTradesResponse { TradeId = tradeId.ToString("D"), UnderlyingSymbol = "SPX", DeskQuantity = deskQuantity, Price = price });

    private async Task<IReadOnlyList<LedgerGap>> GapsAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ReconcileWithTheBook>().FindGapsAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task The_premium_of_an_index_option_is_compared_with_its_contract_multiplier_and_each_disagreement_is_found()
    {
        var agreed = await RegisterAsync(2m, 1_250m);
        Book(agreed, "-2.0000000000", "12.5000000000");

        (await GapsAsync()).ShouldBeEmpty();

        var kept = await RegisterAsync(1m, 1_000m);
        var lost = Guid.NewGuid();
        Book(lost, "3", "1");

        (await GapsAsync()).ShouldBe(
            [
                new LedgerGap(LedgerGapKind.TradeNotInTheLedger, lost, new DeskTrade(lost, 3m, 300m), null),
                new LedgerGap(LedgerGapKind.TradeNotInTheBook, kept, null, new DeskTrade(kept, -1m, 1_000m)),
            ],
            ignoreOrder: true);
    }

    [Fact]
    public void The_gaps_are_measured_by_kind_only_once_a_comparison_was_made()
    {
        using var services = new ServiceCollection().AddMetrics().BuildServiceProvider();
        var meters = services.GetRequiredService<IMeterFactory>();
        var metrics = new TokenLedgerMetrics(meters);
        var measured = new List<(object? Kind, int Gaps)>();
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, listening) =>
        {
            if (instrument.Name == "token_ledger.reconciliation.gaps" && ReferenceEquals(instrument.Meter.Scope, meters))
            {
                listening.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<int>((_, gaps, tags, _) => measured.Add((tags[0].Value, gaps)));
        listener.Start();

        listener.RecordObservableInstruments();
        measured.ShouldBeEmpty();
        metrics.RecordReconciliation([new LedgerGap(LedgerGapKind.TradeNotInTheBook, Guid.NewGuid(), null, null)]);
        listener.RecordObservableInstruments();

        measured.ShouldBe(
        [
            (nameof(LedgerGapKind.TradeNotInTheLedger), 0),
            (nameof(LedgerGapKind.TradeKeptDifferently), 0),
            (nameof(LedgerGapKind.TradeNotInTheBook), 1),
        ]);
    }
}
