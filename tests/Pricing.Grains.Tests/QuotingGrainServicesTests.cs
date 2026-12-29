using System.Reflection;
using MarketHistory.Contracts.Grpc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Pricing.Contracts;
using Quoting.Adapters;
using Quoting.Adapters.OrderBooks;
using Quoting.Entities;
using Quoting.Grains;
using Quoting.UseCases;

namespace Pricing.Grains.Tests;

public sealed class QuotingGrainServicesTests
{
    public class UnusedGrainFactory : DispatchProxy
    {
        protected override object Invoke(MethodInfo? targetMethod, object?[]? args) =>
            throw new InvalidOperationException($"{targetMethod?.Name} is not expected while composing services.");
    }

    private static ServiceProvider ServicesWith(IConfiguration configuration, Action<IServiceCollection>? arrange = null)
    {
        var services = new ServiceCollection();
        services.AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance);
        services.AddSingleton(typeof(ILogger<>), typeof(Logger<>));
        services.AddSingleton(DispatchProxy.Create<IGrainFactory, UnusedGrainFactory>());
        arrange?.Invoke(services);
        services.AddQuotingGrainServices(configuration);
        return services.BuildServiceProvider();
    }

    [Fact]
    public void The_quoting_grains_get_their_options_journal_retention_metrics_hedge_venue_benchmarks_and_clocks()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Quoting:HedgeSliceInterval"] = "00:00:03" }).Build();
        using var services = ServicesWith(configuration);

        services.GetRequiredService<IOptions<QuotingGrainOptions>>().Value.HedgeSliceInterval.ShouldBe(TimeSpan.FromSeconds(3));
        services.GetRequiredService<IQuoteRequestJournalRetention>().ShouldBeOfType<JournalsKeptForever>();
        services.GetServices<Messaging.MessageContracts>().Select(contracts => contracts.JsonMetadata)
            .ShouldBe([Quoting.Contracts.QuotingMessagesJsonContext.Default, RequestHistory.Contracts.DeskDecisionMessagesJsonContext.Default]);
        services.GetRequiredService<QuotingMetrics>().ShouldNotBeNull();
        services.GetRequiredService<IHedgeVenue>().ShouldBeOfType<SimulatedHedgeVenue>();
        services.GetRequiredService<RecordedMarketBenchmarks>().ShouldNotBeNull();
        services.GetRequiredService<IMarketDayHistory>().ShouldBeOfType<MarketDaysOfThePricingParameters>();
        services.GetRequiredKeyedService<TimeProvider>(MarketClock.Key).ShouldBeSameAs(services.GetRequiredService<TimeProvider>());
    }

    [Fact]
    public void The_silo_follows_the_economic_events_and_refuses_a_window_beyond_two_hours()
    {
        using var services = ServicesWith(new ConfigurationBuilder().Build());
        using var tooWide = ServicesWith(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Quoting:WideningAfterAnEvent"] = "02:00:01" }).Build());

        services.GetServices<IHostedService>().ShouldContain(hosted => ReferenceEquals(hosted, services.GetRequiredService<IEconomicEventSchedule>()));
        services.GetRequiredService<IOptions<QuotingGrainOptions>>().Value.EventWindow.ShouldBe(EconomicEventWindow.Default);
        Should.Throw<OptionsValidationException>(() => tooWide.GetRequiredService<IOptions<QuotingGrainOptions>>().Value);
    }

    [Theory]
    [InlineData("Quoting:HedgeOrderBooks:TakerFees:Kraken", "0.5")]
    [InlineData("Quoting:HedgeOrderBooks:ReadTimeout", "00:00:00")]
    public void The_order_books_of_the_hedges_refuse_a_fee_or_a_timeout_that_makes_no_sense(string key, string value)
    {
        using var services = ServicesWith(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { [key] = value }).Build());

        services.GetRequiredService<IVenueOrderBooks>().ShouldBeOfType<PublicVenueOrderBooks>();
        Should.Throw<OptionsValidationException>(() => services.GetRequiredService<IOptions<HedgeOrderBooksOptions>>().Value);
    }

    [Fact]
    public void A_simulated_market_gets_simulated_order_books()
    {
        using var services = ServicesWith(ConfiguredWith("Simulated=true", "RefusingVenue=OKX"));

        services.GetRequiredService<IVenueOrderBooks>().ShouldBeOfType<SimulatedVenueOrderBooks>();
        services.GetRequiredService<IVenueOrderEntry>().ShouldBeOfType<SimulatedOrderEntry>();
        services.GetRequiredService<IOptions<HedgeOrderBooksOptions>>().Value.RefusingVenue.ShouldBe("OKX");
    }

    [Theory]
    [InlineData("Simulated=true", "Enabled=true")]
    [InlineData("Enabled=true", "RefusingVenue=OKX")]
    [InlineData("Simulated=true", "RefusingVenue=Nasdaq")]
    public void Real_and_simulated_order_books_are_never_mixed_nor_a_real_venue_told_to_refuse(string first, string second)
    {
        using var services = ServicesWith(ConfiguredWith(first, second));

        Should.Throw<OptionsValidationException>(() => services.GetRequiredService<IOptions<HedgeOrderBooksOptions>>().Value);
    }

    private static IConfiguration ConfiguredWith(params string[] orderBookSettings) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(orderBookSettings.Select(setting => setting.Split('=')).Select(setting => KeyValuePair.Create<string, string?>($"Quoting:HedgeOrderBooks:{setting[0]}", setting[1])))
            .Build();

    [Fact]
    public async Task The_benchmarks_read_the_history_client_the_host_registered()
    {
        var history = new RecordedMarketForTests();
        using var services = ServicesWith(new ConfigurationBuilder().Build(), collection => collection.AddSingleton<MarketHistoryService.MarketHistoryServiceClient>(history));
        var start = new DateTimeOffset(2026, 12, 21, 9, 0, 0, TimeSpan.Zero);

        (await services.GetRequiredService<RecordedMarketBenchmarks>().TimeWeightedPriceAsync(RecordedMarketForTests.RecordedUnderlying, start, start.AddMinutes(1)))
            .ShouldBe(RecordedMarketForTests.RecordedTimeWeightedPrice);
    }
}
