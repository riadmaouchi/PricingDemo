using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using NSubstitute;
using TraderAgent.Adapters.DeskState;
using TraderAgent.Adapters.Model;
using TraderAgent.Adapters.Readings;
using TraderAgent.Entities;
using TraderAgent.UseCases;

namespace TraderAgent.Adapters.Tests;

public sealed class TraderAgentCompositionTests
{
    private static IHost HostWith(params (string Setting, string Value)[] settings)
    {
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings { EnvironmentName = Environments.Development });
        builder.Configuration.AddInMemoryCollection([new("ConnectionStrings:desk-state", "localhost:1,abortConnect=false"), .. settings.Select(setting => new KeyValuePair<string, string?>($"TraderAgent:{setting.Setting}", setting.Value))]);
        builder.Services.AddSingleton<TimeProvider>(TestClock.Current);
        builder.Services.AddSingleton(Substitute.For<IGrainFactory>());
        builder.Services.AddSingleton(Substitute.For<ISignedInTrader>());
        builder.AddTraderAgent();
        return builder.Build();
    }

    [Theory]
    [InlineData("key")]
    [InlineData("")]
    public void The_agent_is_composed_with_a_key_or_with_the_identity_of_its_pod(string apiKey)
    {
        using var host = HostWith(("Enabled", "true"), ("FoundryResource", "desk-models"), ("FoundryApiKey", apiKey));

        host.Services.GetRequiredService<AnswerTrader>().ShouldNotBeNull();
        host.Services.GetRequiredService<IChatClient>().GetService<ChatClientMetadata>().ShouldNotBeNull().DefaultModelId.ShouldBe("claude-opus-5-5");
    }

    [Fact]
    public void The_agent_is_off_until_the_desk_turns_it_on_and_then_needs_its_foundry_resource()
    {
        using var untouched = HostWith();
        using var withoutResource = HostWith(("Enabled", "true"));

        untouched.Services.GetRequiredService<TraderAgentOptions>().Enabled.ShouldBeFalse();
        Should.Throw<OptionsValidationException>(() => withoutResource.Services.GetRequiredService<TraderAgentOptions>()).Message.ShouldContain("TraderAgent:FoundryResource");
    }

    [Fact]
    public void A_simulated_model_needs_no_foundry_resource_and_never_stands_beside_one()
    {
        using var simulated = HostWith(("Enabled", "true"), ("SimulatesTheModel", "true"));
        using var both = HostWith(("Enabled", "true"), ("SimulatesTheModel", "true"), ("FoundryResource", "desk-models"));

        simulated.Services.GetRequiredService<IChatClient>().ShouldBeOfType<SimulatedModel>();
        Should.Throw<OptionsValidationException>(() => both.Services.GetRequiredService<TraderAgentOptions>()).Message.ShouldContain("never both");
    }

    [Fact]
    public void The_review_of_the_assistant_reads_the_proposals_and_tokens_kept_while_it_answers()
    {
        using var host = HostWith();

        host.Services.GetRequiredService<ReviewAssistant>().ShouldNotBeNull();
        host.Services.GetRequiredService<ITokenHistory>().ShouldBeSameAs(host.Services.GetRequiredService<ITokenLedger>());
        host.Services.GetRequiredService<IProposalHistory>().ShouldBeOfType<ValkeyActionProposals>();
    }

    [Fact]
    public void The_assistant_watches_nothing_until_the_desk_opens_it()
    {
        using var untouched = HostWith();
        using var opened = HostWith(("WatchesTheDesk", "true"), ("WatchedUnderlyings:0", "SOL"));

        var defaults = untouched.Services.GetRequiredService<TraderAgentOptions>();
        (defaults.WatchesTheDesk, defaults.LookInterval, defaults.WatchedShareOfALimit, defaults.MostEventAnswersPerHour, defaults.PauseBetweenEventsOnASubject, defaults.NoticeBeforeMarksEnd)
            .ShouldBe((false, TimeSpan.FromSeconds(15), 0.8m, 20, TimeSpan.FromMinutes(15), TimeSpan.FromMinutes(30)));
        defaults.EffectiveWatchedUnderlyings.ShouldBe(["BTC", "ETH"]);
        opened.Services.GetRequiredService<TraderAgentOptions>().EffectiveWatchedUnderlyings.ShouldBe(["SOL"]);
        opened.Services.GetRequiredService<WatchDesk>().ShouldNotBeNull();
    }

    [Fact]
    public void The_assistant_proposes_nothing_until_the_desk_opens_an_action()
    {
        using var untouched = HostWith();
        using var opened = HostWith(("Actions:PullPrice:Autonomy", "Auto"), ("Actions:WidenSpread:Autonomy", "Bounded"), ("Actions:WidenSpread:Bound", "2"));

        untouched.Services.GetRequiredService<AgentActionRules>().DeskCeiling.Values.ShouldAllBe(setting => setting.Autonomy == ActionAutonomy.Off);
        var ceiling = opened.Services.GetRequiredService<AgentActionRules>().DeskCeiling;
        var policy = new AgentPolicy(ceiling, ceiling);
        policy.OfferedActions.ShouldBe([DeskAction.PullPrice, DeskAction.WidenSpread]);
        policy.CeilingOf(DeskAction.WidenSpread).ShouldBe(new ActionSetting(ActionAutonomy.Bounded, 2));
        opened.Services.GetRequiredService<ProposeAction>().ShouldNotBeNull();
        opened.Services.GetRequiredService<DecideProposal>().ShouldNotBeNull();
    }

    [Theory]
    [InlineData("ApprovalTimeout", "00:00:04")]
    [InlineData("MostActionsPerMinute", "0")]
    [InlineData("PauseBetweenActionsOnARequest", "00:10:01")]
    [InlineData("DailyTokensPerTrader", "0")]
    [InlineData("MostModelCallsPerQuestion", "41")]
    [InlineData("MostOutputTokensPerModelCall", "128001")]
    [InlineData("LongestAnswer", "00:00:09")]
    [InlineData("ConversationRetention", "31.00:00:00")]
    [InlineData("Effort", "None")]
    [InlineData("Model", "")]
    public void A_setting_out_of_its_bounds_is_refused(string setting, string value)
    {
        using var host = HostWith((setting, value));

        Should.Throw<OptionsValidationException>(() => host.Services.GetRequiredService<TraderAgentOptions>()).Message.ShouldContain(setting);
    }

    [Fact]
    public void The_limits_of_an_answer_come_from_the_settings()
    {
        using var host = HostWith(("DailyTokensPerTrader", "9000"), ("MostModelCallsPerQuestion", "4"), ("LongestAnswer", "00:01:00"));

        host.Services.GetRequiredService<TraderAgentLimits>().ShouldBe(new TraderAgentLimits(new DailyTokenCeiling(9_000), 4, TimeSpan.FromMinutes(1)));
    }
}
