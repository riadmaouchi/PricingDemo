using Messaging;
using Microsoft.Extensions.DependencyInjection;
using RequestHistory.Contracts;
using RequestHistory.UseCases;

namespace RequestHistory.Api.IntegrationTests;

public sealed class DeskDecisionArchivingTests(RequestHistoryApiFactory factory) : IClassFixture<RequestHistoryApiFactory>
{
    private static readonly DateTimeOffset DecidedAt = new(2026, 12, 27, 14, 0, 0, TimeSpan.Zero);

    private async Task PublishAsync(DeskDecisionTaken decision) =>
        await factory.Services.GetRequiredService<IMessagePublisher>().PublishIdempotentlyAsync(
            DeskDecisionTopics.DecisionsTaken, decision.UnderlyingSymbol ?? "desk", Guid.NewGuid().ToString(), decision, TestContext.Current.CancellationToken);

    private async Task<string[]> LinesOnceArchivedAsync(int count)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        while (true)
        {
            await using var scope = factory.Services.CreateAsyncScope();
            var lines = await scope.ServiceProvider.GetRequiredService<ExportDeskDecisions>().LinesAsync(DecidedAt, DecidedAt.AddHours(1), timeout.Token).ToArrayAsync(timeout.Token);
            if (lines.Length > count)
            {
                return lines[1..];
            }

            await Task.Delay(TimeSpan.FromMilliseconds(200), timeout.Token);
        }
    }

    [Fact]
    public async Task Decisions_of_the_desk_are_kept_once_and_read_back_in_order_for_their_period()
    {
        var forced = new DeskDecisionTaken(Guid.NewGuid(), DecidedAt, "alice", "ExpiryParametersHeld", "BTC", new DateOnly(2027, 1, 1), "as the underlying", "volatility 0.65", "macro event");
        var later = new DeskDecisionTaken(Guid.NewGuid(), DecidedAt.AddMinutes(1), "bob", "PricingParametersChanged", "ETH", null, "volatility 0.6", "volatility 0.7 forced", null);
        await PublishAsync(forced with { DecisionId = Guid.NewGuid(), DecidedAt = DecidedAt.AddHours(1) });
        await PublishAsync(forced);
        await PublishAsync(forced);
        await PublishAsync(later);

        var lines = await LinesOnceArchivedAsync(2);

        lines.ShouldBe(
        [
            $"{forced.DecisionId},2026-12-27T14:00:00.0000000+00:00,alice,ExpiryParametersHeld,BTC,2027-01-01,as the underlying,volatility 0.65,macro event",
            $"{later.DecisionId},2026-12-27T14:01:00.0000000+00:00,bob,PricingParametersChanged,ETH,,volatility 0.6,volatility 0.7 forced,",
        ]);
    }
}
