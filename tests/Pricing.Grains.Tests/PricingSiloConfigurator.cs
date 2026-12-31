using Messaging;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Orleans.Configuration;
using Orleans.Journaling;
using Orleans.Providers;
using Orleans.Storage;
using Orleans.TestingHost;
using Pricing.Contracts;
using Pricing.UseCases;
using Quoting.Adapters.OrderBooks;
using Quoting.Entities;
using Quoting.Grains;
using Quoting.UseCases;

namespace Pricing.Grains.Tests;

public sealed class PricingSiloConfigurator : ISiloConfigurator
{
    public static readonly TimeSpan MarksLifetime = TimeSpan.FromSeconds(10);

    public static readonly JournalOutagesForTests JournalSharedBySilos = new(new VolatileJournalStorageProvider());

    public void Configure(ISiloBuilder siloBuilder) =>
        ConfigureWithTheJournalOf(siloBuilder, silo => silo.AddJournalStorage(ProviderConstants.DEFAULT_STORAGE_PROVIDER_NAME, _ => JournalSharedBySilos));

    public static void ConfigureWithTheJournalOf(ISiloBuilder siloBuilder, Action<ISiloBuilder> addJournalStorage)
    {
        siloBuilder.Services.AddKeyedSingleton<TimeProvider>(MarketClock.Key, TestClock.Current);
        siloBuilder.Services.AddPricingGrainServices(new ConfigurationBuilder().Build());
        siloBuilder.Services.Configure<PricingGrainOptions>(options =>
        {
            options.StablecoinBasisUnderlying = "TESTUSDT";
            options.StablecoinBasisRefreshInterval = TimeSpan.FromMilliseconds(100);
            options.SpotHistorySamplingInterval = TimeSpan.FromMilliseconds(100);
            options.SpotConflationInterval = TimeSpan.FromMilliseconds(20);
            options.MarksLifetime = MarksLifetime;
            options.DecisionLogRetry = TimeSpan.FromMilliseconds(100);
            options.RevaluationInterval = TimeSpan.FromMilliseconds(50);
            options.TimeDecayRevaluationInterval = TimeSpan.FromMilliseconds(200);
            options.FollowRenewalInterval = TimeSpan.FromMilliseconds(200);
        });
        siloBuilder.Services.AddSingleton<UseCases.IOptionExpirySchedule, ExpiryScheduleForTests>();
        siloBuilder.Services.AddSingleton<IListedOptionChainCatalog>(ListedChainsForTests.Shared);
        siloBuilder.Services.AddSingleton<IUnderlyingPricingParametersCatalog>(ListedChainsForTests.Shared);
        siloBuilder.Services.AddSingleton<MarketHistory.Contracts.Grpc.MarketHistoryService.MarketHistoryServiceClient>(new RecordedMarketForTests());
        siloBuilder.Services.AddSingleton<IEconomicEventSchedule>(ScheduledEventsForTests.Shared);
        siloBuilder.Services.AddSingleton<IMarketDayHistory>(MarketDaysForTests.Shared);
        siloBuilder.Services.AddSingleton<IContractMultipliers, ContractMultipliersForTests>();
        siloBuilder.Services.AddSingleton<IVenueOrderBooks>(OrderBooksForTests.Shared);
        siloBuilder.Services.AddSingleton<IVenueOrderEntry>(provider => new OrderEntryForTests(new SimulatedOrderEntry(provider.GetRequiredService<DollarOrderBooks>())));
        siloBuilder.Services.Configure<HedgeOrderBooksOptions>(books => books.Enabled = true);
        siloBuilder.Services.AddQuotingGrainServices(new ConfigurationBuilder().Build());
        siloBuilder.AddActivityPropagation();
        siloBuilder.AddIncomingGrainCallFilter<GrainCallsHeldForTests>();
        siloBuilder.AddMemoryGrainStorage(QuotingStorage.Name, ReadsBackWhatItWrites);
        siloBuilder.AddMemoryGrainStorage(DeskStorage.Name, ReadsBackWhatItWrites);
        siloBuilder.UseInMemoryReminderService();
        ReminderOutagesForTests.Decorate(siloBuilder.Services);
        siloBuilder.Services.Configure<ReminderOptions>(options => options.MinimumReminderPeriod = TimeSpan.FromSeconds(1));
        addJournalStorage(siloBuilder.AddQuoteStreamJournal());
        siloBuilder.Services.Configure<QuotingGrainOptions>(options =>
        {
            options.QuoteValidity = TimeSpan.FromSeconds(5);
            options.RefreshInterval = TimeSpan.FromMilliseconds(50);
            options.MaximumPremiumPerTrade = 1_000_000m;
            options.MaximumOpenStreamsPerClient = 3;
            options.OverdueRequestCheckInterval = TimeSpan.FromMilliseconds(100);
            options.HaltAnswerDelay = TimeSpan.FromSeconds(1);
            options.HaltedPullRetry = TimeSpan.FromMilliseconds(100);
            options.AwaitedHedgeRetry = TimeSpan.FromMilliseconds(100);
            options.UnpublishedLegsRetry = TimeSpan.FromSeconds(1);
            options.DecisionLogRetry = TimeSpan.FromMilliseconds(100);
            options.MarkOut = new MarkOutSchedule([TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(200), TimeSpan.FromMilliseconds(300)], TimeSpan.FromSeconds(5));
            options.InventoryRefreshInterval = TimeSpan.FromMilliseconds(100);
            options.HedgeSliceInterval = TimeSpan.FromMilliseconds(100);
            options.ParentOrderChildInterval = TimeSpan.FromMilliseconds(100);
            options.TraderAbsenceTimeout = TimeSpan.Zero;
            options.StressMeasureInterval = TimeSpan.FromMilliseconds(50);
            options.ValueAtRiskMeasureInterval = TimeSpan.FromMilliseconds(50);
            options.MarketDaysRefreshInterval = TimeSpan.FromSeconds(1);
            options.StressReadTimeout = TimeSpan.FromMilliseconds(1_500);
            options.StressSmileWait = TimeSpan.FromMilliseconds(200);
            options.AutoPricingRules =
            [
                new AutoPricingRuleSetting { UnderlyingSymbol = "RFSAUTORULES", MinimumQuantity = 0, HalfSpreadInTicks = 3, SkewInTicks = -1 },
                new AutoPricingRuleSetting { UnderlyingSymbol = "RFSAUTORULES", MinimumQuantity = 50, HalfSpreadInTicks = 5, SkewInTicks = 0 },
                new AutoPricingRuleSetting { UnderlyingSymbol = "RFSTIER", MinimumQuantity = 0, HalfSpreadInTicks = 7, SkewInTicks = 1, ClientTier = "Gold" },
                new AutoPricingRuleSetting { UnderlyingSymbol = "RFSDELTARULES", MinimumQuantity = 0, HalfSpreadInTicks = 2, SkewInTicks = 0 },
                new AutoPricingRuleSetting { UnderlyingSymbol = "RFSDELTARULES", MinimumQuantity = 0, HalfSpreadInTicks = 7, SkewInTicks = 1, MinimumAbsoluteDelta = 0.4, MaximumAbsoluteDelta = 0.7 },
                new AutoPricingRuleSetting { UnderlyingSymbol = "RFSEVENT", MinimumQuantity = 0, HalfSpreadInTicks = 2, SkewInTicks = 1, EventWideningInTicks = 4 },
                new AutoPricingRuleSetting { UnderlyingSymbol = "RFSEVENTSPREAD", MinimumQuantity = 0, HalfSpreadInTicks = 2, SkewInTicks = 1, EventWideningInTicks = 4 },
                new AutoPricingRuleSetting { UnderlyingSymbol = "RFSINVENTORY", MinimumQuantity = 0, HalfSpreadInTicks = 2, SkewInTicks = 0, MaximumInventorySkewInTicks = 4 },
                new AutoPricingRuleSetting { UnderlyingSymbol = "RFSDELTATRADER", MinimumQuantity = 0, HalfSpreadInTicks = 7, SkewInTicks = 1, MinimumAbsoluteDelta = 0.4, MaximumAbsoluteDelta = 0.7 },
            ];
        });
        siloBuilder.Services.AddSingleton<IMessagePublisher>(PublishedTradesForTests.Shared);
        siloBuilder.Services.AddSingleton<IQuoteRequestJournalRetention>(JournalRetentionForTests.Shared);
    }

    private static void ReadsBackWhatItWrites(OptionsBuilder<MemoryGrainStorageOptions> storage) =>
        storage.PostConfigure<IGrainStorageSerializer>((options, serializer) => options.GrainStorageSerializer = new ReadBackGrainStorageSerializer(serializer));
}
