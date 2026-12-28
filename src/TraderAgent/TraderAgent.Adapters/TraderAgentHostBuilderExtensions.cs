using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StackExchange.Redis;
using TraderAgent.Adapters.Actions;
using TraderAgent.Adapters.DeskState;
using TraderAgent.Adapters.Model;
using TraderAgent.Adapters.Readings;
using TraderAgent.UseCases;

namespace TraderAgent.Adapters;

public static class TraderAgentHostBuilderExtensions
{
    public const string DeskState = "desk-state";

    private const int LooksASightIsKeptFor = 4;

    public static void AddTraderAgent(this IHostApplicationBuilder builder)
    {
        builder.Services.AddOptions<TraderAgentOptions>()
            .BindConfiguration(TraderAgentOptions.Section)
            .ValidateDataAnnotations()
            .Validate(options => !options.Enabled || options.SimulatesTheModel != !string.IsNullOrWhiteSpace(options.FoundryResource), "An enabled trader agent needs either TraderAgent:FoundryResource or TraderAgent:SimulatesTheModel, never both.")
            .ValidateOnStart();
        builder.AddKeyedRedisClient(DeskState);

        builder.Services.AddSingleton(services => services.GetRequiredService<IOptions<TraderAgentOptions>>().Value);
        builder.Services.AddSingleton(services => services.GetRequiredService<TraderAgentOptions>().ToLimits());
        builder.Services.AddSingleton(services => services.GetRequiredService<TraderAgentOptions>().ToActionRules());
        builder.Services.AddSingleton<TraderAgentMetrics>();
        builder.Services.AddSingleton<DeskReadings>();
        builder.Services.AddHttpClient(MarketNewsReadings.Service, client => client.BaseAddress = new Uri("https+http://market-news-api"));
        builder.Services.AddSingleton<MarketNewsReadings>();
        builder.Services.AddHttpClient(PositionReadings.Service, client => client.BaseAddress = new Uri("https+http://positions-api"));
        builder.Services.AddSingleton<PositionReadings>();
        builder.Services.AddSingleton<ITraderConversations>(services => new ValkeyTraderConversations(DeskStateOf(services), services.GetRequiredService<TraderAgentOptions>().ConversationRetention));
        builder.Services.AddSingleton(services => new ValkeyTokenLedger(DeskStateOf(services)));
        builder.Services.AddSingleton<ITokenLedger>(services => services.GetRequiredService<ValkeyTokenLedger>());
        builder.Services.AddSingleton<ITokenHistory>(services => services.GetRequiredService<ValkeyTokenLedger>());
        builder.Services.AddSingleton<IAnswersInProgress>(services => new ValkeyAnswersInProgress(DeskStateOf(services)));
        builder.Services.AddSingleton(services => new ValkeyActionProposals(DeskStateOf(services), services.GetRequiredService<TraderAgentOptions>().ConversationRetention));
        builder.Services.AddSingleton<IProposalHistory>(services => services.GetRequiredService<ValkeyActionProposals>());
        builder.Services.AddSingleton<IActionProposals>(services => new MeasuredActionProposals(
            services.GetRequiredService<ValkeyActionProposals>(),
            services.GetRequiredService<TraderAgentMetrics>()));
        builder.Services.AddSingleton<IAgentSwitch>(services => new MeasuredAgentSwitch(new ValkeyAgentSwitch(DeskStateOf(services)), services.GetRequiredService<TraderAgentMetrics>()));
        builder.Services.AddSingleton<IAgentSettings>(services => new ValkeyAgentSettings(DeskStateOf(services)));
        builder.Services.AddSingleton<TraderPolicies>();
        builder.Services.AddSingleton<IDeskControls, DeskControls>();
        builder.Services.AddSingleton<ProposeAction>();
        builder.Services.AddSingleton<DecideProposal>();
        builder.Services.AddSingleton<ReviewAssistant>();
        builder.Services.AddSingleton<IChatClient>(services => services.GetRequiredService<TraderAgentOptions>() is { SimulatesTheModel: false } options
            ? FoundryClaude.ChatClientFor(options, FoundryClaude.LongAnswersHttpClient())
            : new SimulatedModel());
        builder.Services.AddSingleton<IDeskAssistant>(services => new ClaudeDeskAssistant(
            services.GetRequiredService<IChatClient>(),
            DeskReadingFunctions.Over(services.GetRequiredService<DeskReadings>(), services.GetRequiredService<MarketNewsReadings>(), services.GetRequiredService<PositionReadings>()),
            services.GetRequiredService<ProposeAction>(),
            services.GetRequiredService<TraderPolicies>(),
            services.GetRequiredService<TraderAgentOptions>(),
            services.GetRequiredService<TraderAgentMetrics>(),
            services.GetRequiredService<TimeProvider>(),
            services.GetRequiredService<ILogger<ClaudeDeskAssistant>>()));
        builder.Services.AddSingleton<AnswerTrader>();
        builder.Services.AddSingleton<IWatchedDesk, WatchedDesk>();
        builder.Services.AddSingleton<IDeskSights>(services => new ValkeyDeskSights(DeskStateOf(services), services.GetRequiredService<TraderAgentOptions>().LookInterval * LooksASightIsKeptFor));
        builder.Services.AddSingleton<IDeskEventsTold>(services => new ValkeyDeskEventsTold(
            DeskStateOf(services),
            services.GetRequiredService<TraderAgentOptions>().MostEventAnswersPerHour,
            services.GetRequiredService<TraderAgentOptions>().PauseBetweenEventsOnASubject,
            services.GetRequiredService<TraderAgentMetrics>(),
            services.GetRequiredService<TimeProvider>()));
        builder.Services.AddSingleton<WatchDesk>();
    }

    private static IConnectionMultiplexer DeskStateOf(IServiceProvider services) => services.GetRequiredKeyedService<IConnectionMultiplexer>(DeskState);
}
