using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using NSubstitute;
using StackExchange.Redis;
using TraderAgent.UseCases;

namespace TraderAgent.Api.Tests;

public sealed class TraderAgentApiFactory(bool isOn, bool watchesTheDesk = false) : WebApplicationFactory<Program>
{
    public IDeskAssistant Assistant { get; } = Substitute.For<IDeskAssistant>();

    public ITokenLedger Ledger { get; } = Substitute.For<ITokenLedger>();

    public IActionProposals Proposals { get; } = Substitute.For<IActionProposals>();

    public IProposalHistory ProposalHistory { get; } = Substitute.For<IProposalHistory>();

    public ITokenHistory TokenHistory { get; } = Substitute.For<ITokenHistory>();

    public IAgentSwitch AgentSwitch { get; } = Substitute.For<IAgentSwitch>();

    public IAgentSettings Settings { get; } = Substitute.For<IAgentSettings>();

    public IDeskControls Desk { get; } = Substitute.For<IDeskControls>();

    public IWatchedDesk WatchedDesk { get; } = Substitute.For<IWatchedDesk>();

    public IDeskSights Sights { get; } = Substitute.For<IDeskSights>();

    public IDeskEventsTold EventsTold { get; } = Substitute.For<IDeskEventsTold>();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:desk-state", "localhost:1,abortConnect=false");
        builder.UseSetting("ConnectionStrings:orleans-clustering", "localhost:1,abortConnect=false");
        builder.UseSetting("Orleans:ClusterId", "tests");
        builder.UseSetting("Orleans:ServiceId", "tests");
        builder.UseSetting("Orleans:Clustering:ProviderType", "Redis");
        builder.UseSetting("Orleans:Clustering:ServiceKey", "orleans-clustering");
        builder.UseSetting("Authentication:Authority", TestAccessTokens.Issuer);
        builder.UseSetting("TraderAgent:Enabled", isOn.ToString());
        builder.UseSetting("TraderAgent:FoundryResource", isOn ? "desk-models" : "");
        builder.UseSetting("TraderAgent:WatchesTheDesk", watchesTheDesk.ToString());
        builder.UseSetting("TraderAgent:Actions:PullPrice:Autonomy", "Propose");
        builder.UseSetting("TraderAgent:Actions:WidenSpread:Autonomy", "Bounded");
        builder.UseSetting("TraderAgent:Actions:WidenSpread:Bound", "2");
        Settings.ReadAsync(Arg.Any<string>()).Returns((AgentSettingsRevision?)null);
        builder.ConfigureTestServices(services =>
        {
            foreach (var clusterConnection in services.Where(ConnectsToTheCluster).ToArray())
            {
                services.Remove(clusterConnection);
            }

            services.AddKeyedSingleton("desk-state", Substitute.For<IConnectionMultiplexer>());
            services.AddKeyedSingleton("orleans-clustering", Substitute.For<IConnectionMultiplexer>());
            var conversations = Substitute.For<ITraderConversations>();
            conversations.ReadAsync(Arg.Any<string>(), Arg.Any<DateOnly>()).Returns((string?)null);
            var answers = Substitute.For<IAnswersInProgress>();
            answers.TryStartAsync(Arg.Any<string>(), Arg.Any<TimeSpan>()).Returns(Substitute.For<IAsyncDisposable>());
            services.AddSingleton(conversations);
            services.AddSingleton(answers);
            services.AddSingleton(Ledger);
            services.AddSingleton(Proposals);
            services.AddSingleton(ProposalHistory);
            services.AddSingleton(TokenHistory);
            services.AddSingleton(AgentSwitch);
            services.AddSingleton(Settings);
            services.AddSingleton(Desk);
            services.AddSingleton(WatchedDesk);
            services.AddSingleton(Sights);
            services.AddSingleton(EventsTold);
            if (isOn)
            {
                services.AddSingleton(Assistant);
            }

            services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
            {
                var configuration = new OpenIdConnectConfiguration { Issuer = TestAccessTokens.Issuer };
                configuration.SigningKeys.Add(TestAccessTokens.SigningKey);
                options.Configuration = configuration;
                options.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(configuration);
                options.TokenValidationParameters.ValidIssuer = TestAccessTokens.Issuer;
                options.TokenValidationParameters.IssuerSigningKey = TestAccessTokens.SigningKey;
            });
        });
    }

    private static bool ConnectsToTheCluster(ServiceDescriptor service) =>
        service.ServiceType == typeof(IHostedService)
        && (service.ImplementationType ?? service.ImplementationFactory?.Method.DeclaringType)?.Assembly.GetName().Name?.StartsWith("Orleans", StringComparison.Ordinal) == true;
}
