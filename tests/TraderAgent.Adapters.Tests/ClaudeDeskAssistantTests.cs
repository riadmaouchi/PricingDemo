using System.Diagnostics.Metrics;
using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using Pricing.Contracts;
using TraderAgent.Adapters.Model;
using TraderAgent.Adapters.Readings;
using TraderAgent.Entities;
using TraderAgent.UseCases;

namespace TraderAgent.Adapters.Tests;

public sealed class ClaudeDeskAssistantTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 24, 9, 30, 0, TimeSpan.Zero);

    private readonly FoundryDouble foundry = new();
    private readonly HttpClient http;
    private readonly ServiceProvider metering = new ServiceCollection().AddMetrics().BuildServiceProvider();
    private readonly LedgerInMemory ledger = new();
    private readonly IUnderlyingGrain bitcoin = Substitute.For<IUnderlyingGrain>();
    private readonly IDeskControls controls = Substitute.For<IDeskControls>();
    private readonly IActionProposals proposals = Substitute.For<IActionProposals>();
    private readonly IAgentSettings settings = Substitute.For<IAgentSettings>();
    private readonly TraderAgentOptions options = new() { FoundryResource = "desk-models", FoundryApiKey = "key-of-the-tests", RefusalFallbackModel = null };

    public ClaudeDeskAssistantTests()
    {
        http = new HttpClient(foundry);
        proposals.LatestAsync("ada").Returns([]);
        settings.ReadAsync("ada").Returns((AgentSettingsRevision?)null);
        bitcoin.DescribeCompositeSpotAsync().Returns(new CompositeSpotReading(46_800, Now));
        bitcoin.DescribeSpotHistoryAsync().Returns(new SpotHistoryReading([Now.AddHours(-1)], [47_000], 46_000));
    }

    public void Dispose()
    {
        http.Dispose();
        foundry.Dispose();
        metering.Dispose();
    }

    private async Task<List<AnswerStep>> AskAsync(string question, string? conversation = null, long dailyTokens = 1_000_000, CancellationToken? cancellationToken = null)
    {
        var grains = Substitute.For<IGrainFactory>();
        grains.GetGrain<IUnderlyingGrain>("BTC").Returns(bitcoin);
        var time = new FakeTimeProvider(Now);
        var policies = new TraderPolicies(settings, options.ToActionRules(), time);
        var assistant = new ClaudeDeskAssistant(
            options.SimulatesTheModel ? new SimulatedModel() : FoundryClaude.ChatClientFor(options, http),
            DeskReadingFunctions.Over(new DeskReadings(grains, time), new MarketNewsReadings(Substitute.For<IHttpClientFactory>(), Substitute.For<ISignedInTrader>()), new PositionReadings(Substitute.For<IHttpClientFactory>(), Substitute.For<ISignedInTrader>())),
            new ProposeAction(controls, proposals, Substitute.For<IAgentSwitch>(), policies, options.ToActionRules(), time),
            policies,
            options,
            new TraderAgentMetrics(metering.GetRequiredService<IMeterFactory>()),
            time,
            NullLogger<ClaudeDeskAssistant>.Instance);
        var limits = options.ToLimits() with { DailyTokens = new DailyTokenCeiling(dailyTokens) };
        var turn = new AssistantTurn(new AssistedTrader("ada", "Ada"), TraderQuestion.From(question)!, conversation, new QuestionBudget("ada", new DateOnly(2026, 12, 24), limits, ledger));
        return await assistant.AnswerAsync(turn, cancellationToken ?? TestContext.Current.CancellationToken).ToListAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task The_model_reads_the_desk_then_answers_from_what_it_read()
    {
        foundry.Reads("describe_spot", """{"underlyingSymbol":"btc"}""").Writes("BTC is at 46,800.");

        var steps = await AskAsync("where is bitcoin?");

        steps[..^1].ShouldBe([new DeskRead("describe_spot"), new AnswerText("BTC is at 46,800.")]);
        steps[^1].ShouldBeOfType<AssistantFinished>().Ending.ShouldBe(AnswerEnding.Answered);
        foundry.Calls.Count.ShouldBe(2);
        ReadingsReturnedIn(foundry.Calls[1]).ShouldHaveSingleItem().ShouldContain("46800");
    }

    [Fact]
    public async Task A_simulated_model_reads_the_desk_as_the_question_says_and_spends_nothing()
    {
        options.SimulatesTheModel = true;

        var steps = await AskAsync("""describe_spot {"underlyingSymbol":"btc"}""");

        steps[0].ShouldBe(new DeskRead("describe_spot"));
        steps[1].ShouldBeOfType<AnswerText>().Text.ShouldContain("46800");
        steps[^1].ShouldBeOfType<AssistantFinished>().Ending.ShouldBe(AnswerEnding.Answered);
        foundry.Calls.ShouldBeEmpty();
        ledger.Spent.ShouldBe(0);
    }

    [Fact]
    public async Task Each_request_reaches_the_foundry_resource_with_the_model_its_effort_adaptive_thinking_and_caching()
    {
        foundry.Writes("Hello.");

        await AskAsync("hello");

        var call = foundry.Calls.ShouldHaveSingleItem();
        call.Address.Host.ShouldBe("desk-models.services.ai.azure.com");
        call.ApiKey.ShouldBe("key-of-the-tests");
        call.Body.GetProperty("model").GetString().ShouldBe("claude-opus-5-5");
        call.Body.GetProperty("max_tokens").GetInt32().ShouldBe(32_000);
        call.Body.GetProperty("output_config").GetProperty("effort").GetString().ShouldBe("medium");
        call.Body.GetProperty("thinking").GetProperty("type").GetString().ShouldBe("adaptive");
        call.Body.GetProperty("cache_control").GetProperty("type").GetString().ShouldBe("ephemeral");
        call.Body.GetProperty("stream").GetBoolean().ShouldBeTrue();
        call.Body.GetProperty("messages")[0].GetProperty("content")[0].GetProperty("text").GetString().ShouldBe("[2026-12-24T09:30:00Z] hello");
    }

    [Fact]
    public async Task The_model_is_only_offered_readings_with_strict_arguments()
    {
        foundry.Writes("Hello.");

        await AskAsync("hello");

        var tools = foundry.Calls.ShouldHaveSingleItem().Body.GetProperty("tools").EnumerateArray().ToArray();
        tools.Select(tool => tool.GetProperty("name").GetString()).ShouldBe(["describe_chain_inputs", "describe_desk", "describe_desk_marks", "describe_desk_result", "describe_economic_calendar", "describe_positions", "describe_request_pricing", "describe_requests", "describe_spot", "describe_venue_announcements", "describe_venues"]);
        tools.ShouldAllBe(tool => tool.GetProperty("strict").GetBoolean() && !tool.GetProperty("input_schema").GetProperty("additionalProperties").GetBoolean());
    }

    [Fact]
    public async Task The_model_is_offered_the_actions_the_desk_opened_and_a_proposal_changes_nothing()
    {
        var request = Guid.Parse("0199a000-0000-7000-8000-000000000007");
        options.Actions[DeskAction.PullPrice] = new ActionSettingOptions { Autonomy = ActionAutonomy.Propose };
        options.Actions[DeskAction.NarrowSpread] = new ActionSettingOptions { Autonomy = ActionAutonomy.Propose };
        controls.DescribeRequestAsync(request).Returns(new ControlledRequest(4, true, 3, 0, true, false, true));
        foundry.Reads("propose_pull", $$"""{"requestId":"{{request}}","why":"Deribit is silent"}""").Writes("I proposed to pull it.");

        await AskAsync("anything unsafe?");

        var first = foundry.Calls[0].Body;
        first.GetProperty("tools").EnumerateArray().Select(tool => tool.GetProperty("name").GetString()!).Where(name => name.StartsWith("propose_", StringComparison.Ordinal)).ShouldBe(["propose_half_spread", "propose_pull"]);
        first.GetProperty("tools").EnumerateArray().ShouldAllBe(tool => tool.GetProperty("strict").GetBoolean());
        first.GetProperty("system").GetRawText().ShouldContain("A proposal changes nothing until the trader approves it");
        ReadingsReturnedIn(foundry.Calls[1]).ShouldHaveSingleItem().ShouldContain("Shown to the trader");
        await proposals.Received(1).KeepAsync(Arg.Is<ActionProposal>(proposal => proposal.Trader == "ada" && proposal.Proposed.Why == "Deribit is silent" && proposal.Status == ProposalStatus.Waiting));
        await controls.DidNotReceive().RunAsync(Arg.Any<ProposedAction>(), Arg.Any<string>());
    }

    [Fact]
    public async Task The_next_question_repeats_the_conversation_byte_for_byte_so_it_stays_cached_and_its_thinking_valid()
    {
        foundry.Reads("describe_spot", """{"underlyingSymbol":"BTC"}""").Writes("46,800.").Writes("Still 46,800.");

        var first = (await AskAsync("where is bitcoin?"))[^1].ShouldBeOfType<AssistantFinished>();
        await AskAsync("and now?", first.Conversation);

        var before = foundry.Calls[1].Body.GetProperty("messages").EnumerateArray().Select(message => message.GetRawText()).ToArray();
        var after = foundry.Calls[2].Body.GetProperty("messages").EnumerateArray().Select(message => message.GetRawText()).ToArray();
        after[..before.Length].ShouldBe(before);
        after.Length.ShouldBe(before.Length + 2);
        after[before.Length].ShouldContain("c2lnbmVk");
        foundry.Calls[2].Body.GetProperty("tools").GetRawText().ShouldBe(foundry.Calls[1].Body.GetProperty("tools").GetRawText());
        foundry.Calls[2].Body.GetProperty("system").GetRawText().ShouldBe(foundry.Calls[1].Body.GetProperty("system").GetRawText());
    }

    [Fact]
    public async Task A_conversation_held_with_another_model_starts_again_instead_of_being_refused()
    {
        foundry.Writes("First.").Writes("Second.");
        var first = (await AskAsync("one"))[^1].ShouldBeOfType<AssistantFinished>();
        options.Model = "claude-opus-5-6";

        await AskAsync("two", first.Conversation);

        foundry.Calls[1].Body.GetProperty("messages").GetArrayLength().ShouldBe(1);
    }

    [Fact]
    public async Task Every_token_of_every_model_call_counts_for_the_trader()
    {
        using var tokens = new MeterListener();
        Dictionary<string, long> counted = [];
        tokens.InstrumentPublished = (instrument, listener) =>
        {
            if (instrument.Meter.Scope == metering.GetRequiredService<IMeterFactory>())
            {
                listener.EnableMeasurementEvents(instrument);
            }
        };
        tokens.SetMeasurementEventCallback<long>((_, count, tags, _) =>
        {
            var labels = tags.ToArray().ToDictionary(tag => tag.Key, tag => (string)tag.Value!);
            labels["trader"].ShouldBe("ada");
            labels["model"].ShouldBe("claude-opus-5-5");
            counted[labels["kind"]] = counted.GetValueOrDefault(labels["kind"]) + count;
        });
        tokens.Start();
        foundry.Reads("describe_spot", """{"underlyingSymbol":"BTC"}""").Writes("46,800.");

        await AskAsync("where is bitcoin?");

        ledger.Spent.ShouldBe(2 * (10 + 100 + 1_000 + 20));
        counted.ShouldBe(new Dictionary<string, long> { ["input"] = 220, ["cached-input"] = 2_000, ["output"] = 40 }, ignoreOrder: true);
    }

    [Fact]
    public async Task The_answer_stops_between_two_model_calls_once_the_tokens_of_the_day_are_spent()
    {
        foundry.Reads("describe_spot", """{"underlyingSymbol":"BTC"}""");

        var steps = await AskAsync("where is bitcoin?", dailyTokens: 1_000);

        steps.ShouldBe([new DeskRead("describe_spot"), new AssistantFinished(AnswerEnding.DailyTokensSpent, null)]);
        foundry.Calls.Count.ShouldBe(1);
    }

    [Fact]
    public async Task An_answer_broken_off_before_its_end_is_charged_the_most_it_could_have_written()
    {
        foundry.BreaksOffWhileAnswering();

        var steps = await AskAsync("hello");

        steps.ShouldBe([new AssistantFinished(AnswerEnding.CutShort, null)]);
        ledger.Spent.ShouldBe(1_111 + options.MostOutputTokensPerModelCall);
    }

    [Fact]
    public async Task An_answer_the_trader_leaves_before_its_first_word_is_charged_too()
    {
        using var leaves = new CancellationTokenSource();
        foundry.NeverAnswers(leaves);

        await Should.ThrowAsync<OperationCanceledException>(() => AskAsync("hello", cancellationToken: leaves.Token));

        ledger.Spent.ShouldBe(options.MostOutputTokensPerModelCall);
    }

    [Fact]
    public async Task A_request_the_model_refused_before_answering_is_told_and_costs_nothing()
    {
        foundry.Refuses(HttpStatusCode.BadRequest);

        (await AskAsync("hello")).ShouldBe([new AssistantFinished(AnswerEnding.ModelUnavailable, null)]);

        ledger.Spent.ShouldBe(0);
    }

    [Theory]
    [InlineData("max_tokens", AnswerEnding.CutShort)]
    [InlineData("refusal", AnswerEnding.DeclinedByTheModel)]
    [InlineData("schema_enforcement_failed", AnswerEnding.CutShort)]
    public async Task An_answer_that_did_not_reach_its_end_is_told_and_never_kept(string stopReason, AnswerEnding ending)
    {
        foundry.Writes("Half", stopReason);

        (await AskAsync("hello"))[^1].ShouldBe(new AssistantFinished(ending, null));
    }

    [Fact]
    public async Task A_reading_the_desk_cannot_give_is_explained_to_the_model_which_goes_on()
    {
        foundry.Reads("describe_chain_inputs", """{"underlyingSymbol":"BTC","expiryDate":"25/12/2026"}""").Writes("I need a date.");

        var steps = await AskAsync("inputs?");

        steps[^1].ShouldBeOfType<AssistantFinished>().Ending.ShouldBe(AnswerEnding.Answered);
        ReadingsReturnedIn(foundry.Calls[1]).ShouldHaveSingleItem().ShouldContain("yyyy-MM-dd");
    }

    [Fact]
    public async Task An_unexpected_failure_of_the_desk_never_shows_its_details_to_the_model()
    {
        bitcoin.DescribeCompositeSpotAsync().Returns(Task.FromException<CompositeSpotReading?>(new InvalidOperationException("silo 10.0.3.7 unreachable")));
        foundry.Reads("describe_spot", """{"underlyingSymbol":"BTC"}""").Writes("I could not read it.");

        await AskAsync("where is bitcoin?");

        ReadingsReturnedIn(foundry.Calls[1]).ShouldHaveSingleItem().ShouldNotContain("10.0.3.7");
    }

    [Fact]
    public async Task A_question_the_model_declines_is_answered_to_its_end_by_the_fallback_model()
    {
        options.RefusalFallbackModel = "claude-opus-4-8";
        foundry.WritesNothingAndDeclines("credit").Reads("describe_spot", """{"underlyingSymbol":"BTC"}""").Writes("BTC is at 46,800.");

        var steps = await AskAsync("where is bitcoin?");

        foundry.Calls.Select(call => call.Body.GetProperty("model").GetString()).ShouldBe(["claude-opus-5-5", "claude-opus-4-8", "claude-opus-4-8"]);
        steps.OfType<AnswerText>().ShouldBe([new AnswerText("BTC is at 46,800.")]);
        steps[^1].ShouldBeOfType<AssistantFinished>().Ending.ShouldBe(AnswerEnding.Answered);
    }

    private static string[] ReadingsReturnedIn(FoundryCall call) =>
    [
        .. call.Body.GetProperty("messages").EnumerateArray()
            .Where(message => message.GetProperty("role").GetString() == "user")
            .SelectMany(message => message.GetProperty("content").EnumerateArray())
            .Where(content => content.GetProperty("type").GetString() == "tool_result")
            .Select(content => content.GetProperty("content").GetRawText()),
    ];

    private sealed class LedgerInMemory : ITokenLedger
    {
        public long Spent { get; private set; }

        public Task<long> SpentAsync(string trader, DateOnly day) => Task.FromResult(Spent);

        public Task<long> SpendAsync(string trader, DateOnly day, long tokens) => Task.FromResult(Spent += tokens);
    }
}
