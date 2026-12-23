using MarketData.Contracts;
using MarketHistory.Adapters.Archive;
using MarketHistory.Entities;
using MarketHistory.UseCases;
using Messaging;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace MarketHistory.Adapters.IntegrationTests;

[Collection(MarketHistoryDatabaseCollection.Name)]
public sealed class RecorderCompositionTests(MarketHistoryDatabase database)
{
    private sealed class RecorderWithoutConsumers(string connectionString, string? archiveDirectory = null) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("MarketHistory:Archive:Directory", archiveDirectory ?? string.Empty);
            builder.UseSetting("MarketHistory:Archive:DaysToCatchUp", "2");
            builder.UseSetting("ConnectionStrings:market-history-db", connectionString);
            builder.UseSetting("ConnectionStrings:messaging", "nats://localhost:4222");
            builder.UseSetting("Authentication:Authority", TestAccessTokens.Issuer);
            builder.ConfigureTestServices(services => services.RemoveAll<IHostedService>());
        }
    }

    [Fact]
    public async Task The_recorder_built_with_development_validation_records_what_the_feeders_publish_once_for_each_pair()
    {
        await using var recorder = new RecorderWithoutConsumers(database.ConnectionString);
        await using var scope = recorder.Services.CreateAsyncScope();
        var spotTicks = scope.ServiceProvider.GetRequiredService<IMessageHandler<VenueSpotTick>>();
        var optionChains = scope.ServiceProvider.GetRequiredService<IMessageHandler<OptionChainQuotesTick>>();
        var quotedAt = new DateTimeOffset(2026, 12, 22, 10, 0, 0, TimeSpan.Zero);
        var chain = new OptionChainQuotesTick(
            "RELAYCOIN",
            new DateOnly(2026, 12, 25),
            "deribit",
            quotedAt,
            [new ListedOptionQuoteLine("RELAYCOIN-25DEC26-100-C", 100m, "Call", 0.05m, 0.06m, 0.055m, 0.6, 12.5m, 3m, quotedAt)],
            101.75m,
            101.5m,
            true);

        await spotTicks.HandleAsync(new VenueSpotTick("relaycoin", "kraken", 101.5, quotedAt), TestContext.Current.CancellationToken);
        await spotTicks.HandleAsync(new VenueSpotTick("relaycoin", "kraken", 101.5, quotedAt), TestContext.Current.CancellationToken);
        await optionChains.HandleAsync(chain, TestContext.Current.CancellationToken);
        await optionChains.HandleAsync(chain, TestContext.Current.CancellationToken);

        await using var context = database.NewContext();
        var sample = await context.OptionQuotes.AsNoTracking().SingleAsync(quote => quote.UnderlyingSymbol == "RELAYCOIN", TestContext.Current.CancellationToken);
        (sample.BidAmount, sample.AskAmount, sample.ForwardPrice, sample.ForwardIndexPrice, sample.IsForwardFuturesPrice).ShouldBe((12.5m, 3m, 101.75m, 101.5m, true));
        (await context.SpotTicks.CountAsync(tick => tick.UnderlyingSymbol == "RELAYCOIN", TestContext.Current.CancellationToken)).ShouldBe(1);
        (await context.OptionQuotes.CountAsync(quote => quote.UnderlyingSymbol == "RELAYCOIN", TestContext.Current.CancellationToken)).ShouldBe(1);
        var tradedSeconds = scope.ServiceProvider.GetRequiredService<IMessageHandler<VenueTradedSecond>>();
        await tradedSeconds.HandleAsync(new VenueTradedSecond("relaycoin", "binance", quotedAt, 1.5, 101, 102, 101.5, 3), TestContext.Current.CancellationToken);
        await tradedSeconds.HandleAsync(new VenueTradedSecond("relaycoin", "binance", quotedAt, 1.5, 101, 102, 101.5, 3), TestContext.Current.CancellationToken);
        (await context.TradedSeconds.CountAsync(second => second.UnderlyingSymbol == "RELAYCOIN", TestContext.Current.CancellationToken)).ShouldBe(1);
    }

    [Fact]
    public async Task The_recorder_archives_the_finished_days_it_recorded_into_its_archive_directory_once()
    {
        var archiveDirectory = Directory.CreateTempSubdirectory("market-archive-").FullName;
        try
        {
            await using var recorder = new RecorderWithoutConsumers(database.ConnectionString, archiveDirectory);
            var yesterday = TestClock.Current.GetUtcNow().AddDays(-1);
            await using (var scope = recorder.Services.CreateAsyncScope())
            {
                await scope.ServiceProvider.GetRequiredService<IMessageHandler<VenueSpotTick>>()
                    .HandleAsync(new VenueSpotTick("archivecoin", "kraken", 42.5, yesterday), TestContext.Current.CancellationToken);
            }

            var outcomes = await recorder.Services.ArchiveFinishedMarketDaysAsync(TestContext.Current.CancellationToken);
            var again = await recorder.Services.ArchiveFinishedMarketDaysAsync(TestContext.Current.CancellationToken);

            var spot = outcomes.Single(outcome => outcome.Path.UnderlyingSymbol == "ARCHIVECOIN" && outcome.Path.Kind == ArchivedKind.SpotTicks);
            (spot.Outcome, spot.Rows, spot.Path.Day).ShouldBe((DayExport.Exported, 1, DateOnly.FromDateTime(yesterday.UtcDateTime)));
            File.Exists(Path.Combine(archiveDirectory, spot.Path.RelativePath)).ShouldBeTrue();
            again.Single(outcome => outcome.Path == spot.Path).Outcome.ShouldBe(DayExport.AlreadyArchived);
        }
        finally
        {
            Directory.Delete(archiveDirectory, recursive: true);
        }
    }

    [Fact]
    public async Task The_recorder_refuses_to_archive_without_an_archive_directory()
    {
        await using var recorder = new RecorderWithoutConsumers(database.ConnectionString);

        await Should.ThrowAsync<InvalidOperationException>(() => recorder.Services.ArchiveFinishedMarketDaysAsync(TestContext.Current.CancellationToken));
    }
}
