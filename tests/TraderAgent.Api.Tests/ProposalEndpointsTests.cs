using System.Net;
using System.Net.Http.Headers;
using NSubstitute;
using TraderAgent.Entities;
using TraderAgent.UseCases;

namespace TraderAgent.Api.Tests;

public sealed class ProposalEndpointsTests
{
    private const string Actions = "/v1/assistant/actions";

    private static readonly Guid Request = Guid.Parse("0199a000-0000-7000-8000-000000000007");

    private static HttpClient ClientOf(TraderAgentApiFactory api, string scope = "trader-agent.ask")
    {
        var client = api.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestAccessTokens.IssueForSubject("ada", scope));
        return client;
    }

    private static ActionProposal Held(TraderAgentApiFactory api)
    {
        var proposal = ActionProposal.Of(Guid.CreateVersion7(), "ada", new ProposedAction(DeskAction.PullPrice, Request, null, 0, 12, "Deribit is silent"), TestClock.Current.GetUtcNow(), TimeSpan.FromMinutes(5));
        api.Proposals.ReadAsync("ada", proposal.Id).Returns(proposal);
        api.Proposals.LatestAsync("ada").Returns([proposal]);
        api.Proposals.ReplaceAsync(proposal, Arg.Any<ActionProposal>()).Returns(true);
        return proposal;
    }

    [Fact]
    public async Task The_trader_reads_what_the_assistant_proposes_and_may_do()
    {
        await using var api = new TraderAgentApiFactory(isOn: true);
        var proposal = Held(api);
        api.AgentSwitch.IsOffAsync("ada").Returns(true);
        using var client = ClientOf(api);

        var described = (await client.GetFromJsonAsync<AssistantActionsResponse>(Actions, TestContext.Current.CancellationToken)).ShouldNotBeNull();

        described.IsSwitchedOff.ShouldBeTrue();
        described.OfferedActions.ShouldBe(["PullPrice", "WidenSpread"]);
        described.Settings.ShouldBe([new ActionSettingResponse("PullPrice", "Propose", 0, "Propose", 0), new ActionSettingResponse("WidenSpread", "Propose", 2, "Bounded", 2)]);
        described.Proposals.ShouldHaveSingleItem().ShouldBe(new ProposalResponse(proposal.Id, "PullPrice", Request, null, "Deribit is silent", "Waiting", false, proposal.ProposedAt, proposal.ExpiresAt));
    }

    [Fact]
    public async Task Proposed_marks_name_their_expiry_and_both_shifts()
    {
        await using var api = new TraderAgentApiFactory(isOn: true);
        var marks = new ProposedMarks("BTC", new DateOnly(2027, 1, 29), 1.5m, -0.5m);
        api.Proposals.LatestAsync("ada").Returns([ActionProposal.Of(Guid.CreateVersion7(), "ada", new ProposedAction(DeskAction.ChangeDeskMarks, null, null, 1.5m, 4, "the smile lags", marks), TestClock.Current.GetUtcNow(), TimeSpan.FromMinutes(5))]);
        using var client = ClientOf(api);

        var described = (await client.GetFromJsonAsync<AssistantActionsResponse>(Actions, TestContext.Current.CancellationToken)).ShouldNotBeNull();

        described.Proposals.ShouldHaveSingleItem().Marks.ShouldBe(new ProposedMarksResponse("BTC", new DateOnly(2027, 1, 29), 1.5m, -0.5m));
    }

    [Fact]
    public async Task The_trader_reviews_a_week_of_proposals_and_tokens_unless_another_length_is_asked()
    {
        await using var api = new TraderAgentApiFactory(isOn: true);
        var pulled = Held(api) with { Status = ProposalStatus.Done };
        api.ProposalHistory.SinceAsync("ada", Arg.Any<DateTimeOffset>()).Returns([pulled]);
        api.TokenHistory.SpentOnAsync("ada", Arg.Any<IReadOnlyList<DateOnly>>()).Returns(call => [.. call.Arg<IReadOnlyList<DateOnly>>().Select(day => new DayOfTokens(day, 1_200))]);
        using var client = ClientOf(api);

        var week = (await client.GetFromJsonAsync<AssistantReviewResponse>($"{Actions}/review", TestContext.Current.CancellationToken)).ShouldNotBeNull();
        var month = (await client.GetFromJsonAsync<AssistantReviewResponse>($"{Actions}/review?days=30", TestContext.Current.CancellationToken)).ShouldNotBeNull();

        week.Actions.ShouldBe([new ActionReviewResponse("PullPrice", 1, 1, 0, 0, 0, 0)]);
        (week.Tokens.Count, month.Tokens.Count).ShouldBe((7, 30));
        week.Tokens.ShouldAllBe(day => day.Tokens == 1_200);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(31)]
    public async Task A_review_beyond_what_is_kept_is_refused(int days)
    {
        await using var api = new TraderAgentApiFactory(isOn: true);
        using var client = ClientOf(api);

        using var response = await client.GetAsync($"{Actions}/review?days={days}", TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        await api.ProposalHistory.DidNotReceiveWithAnyArgs().SinceAsync(default!, default);
    }

    [Fact]
    public async Task An_approval_answers_with_what_became_of_the_proposal()
    {
        await using var api = new TraderAgentApiFactory(isOn: true);
        var proposal = Held(api);
        using var client = ClientOf(api);

        using var response = await client.PostAsync($"{Actions}/{proposal.Id}/approval", null, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var decision = (await response.Content.ReadFromJsonAsync<DecisionResponse>(TestContext.Current.CancellationToken)).ShouldNotBeNull();
        (decision.Outcome, decision.Proposal.ShouldNotBeNull().Status).ShouldBe(("NotPossibleNow", "OutOfDate"));
        await api.Desk.DidNotReceive().RunAsync(Arg.Any<ProposedAction>(), Arg.Any<string>());
    }

    [Fact]
    public async Task A_rejection_settles_the_proposal()
    {
        await using var api = new TraderAgentApiFactory(isOn: true);
        var proposal = Held(api);
        using var client = ClientOf(api);

        using var response = await client.PostAsync($"{Actions}/{proposal.Id}/rejection", null, TestContext.Current.CancellationToken);

        (await response.Content.ReadFromJsonAsync<ProposalResponse>(TestContext.Current.CancellationToken)).ShouldNotBeNull().Status.ShouldBe("Rejected");
    }

    [Theory]
    [InlineData("approval")]
    [InlineData("rejection")]
    public async Task A_proposal_that_is_not_the_traders_is_not_found(string decision)
    {
        await using var api = new TraderAgentApiFactory(isOn: true);
        api.Proposals.ReadAsync(Arg.Any<string>(), Arg.Any<Guid>()).Returns((ActionProposal?)null);
        using var client = ClientOf(api);

        using var response = await client.PostAsync($"{Actions}/{Guid.NewGuid()}/{decision}", null, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task The_trader_chooses_what_the_assistant_may_do()
    {
        await using var api = new TraderAgentApiFactory(isOn: true);
        using var client = ClientOf(api);

        using var response = await client.PutAsJsonAsync($"{Actions}/settings", new AssistantSettingsRequest([new("PullPrice", "Off"), new("WidenSpread", "Bounded", 1)]), TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var kept = (AgentSettingsRevision)api.Settings.ReceivedCalls().Single(call => call.GetMethodInfo().Name == nameof(IAgentSettings.KeepAsync)).GetArguments()[1]!;
        kept.Settings.ShouldBe(new Dictionary<DeskAction, ActionSetting> { [DeskAction.PullPrice] = new(ActionAutonomy.Off), [DeskAction.WidenSpread] = new(ActionAutonomy.Bounded, 1) }, ignoreOrder: true);
    }

    [Theory]
    [InlineData("""{"settings":[{"action":"WidenSpread","autonomy":"Bounded","bound":3}]}""", "Beyond what the desk allows: WidenSpread.")]
    [InlineData("""{"settings":[{"action":"PullPrice","autonomy":"Sometimes"}]}""", "Each setting names")]
    [InlineData("""{"settings":[{"action":"SellEverything","autonomy":"Off"}]}""", "Each setting names")]
    [InlineData("""{"settings":[{"action":"PullPrice","autonomy":"Off"},{"action":"PullPrice","autonomy":"Propose"}]}""", "Each setting names")]
    [InlineData("""{"settings":[{"action":"0","autonomy":"0"}]}""", "Each setting names")]
    [InlineData("""{"settings":[null]}""", "Each setting names")]
    [InlineData("{}", "Each setting names")]
    public async Task A_setting_the_desk_does_not_allow_or_understand_is_refused(string body, string why)
    {
        await using var api = new TraderAgentApiFactory(isOn: true);
        using var client = ClientOf(api);
        using var content = new StringContent(body, System.Text.Encoding.UTF8, "application/json");

        using var response = await client.PutAsync($"{Actions}/settings", content, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).ShouldContain(why);
        await api.Settings.DidNotReceive().KeepAsync(Arg.Any<string>(), Arg.Any<AgentSettingsRevision>());
    }

    [Fact]
    public async Task The_trader_switches_the_actions_off_and_nobody_without_the_scope_does()
    {
        await using var api = new TraderAgentApiFactory(isOn: true);
        using var client = ClientOf(api);
        using var reader = ClientOf(api, "positions.read");

        using var switched = await client.PutAsJsonAsync($"{Actions}/switch", new AssistantSwitchRequest(true), TestContext.Current.CancellationToken);
        using var forbidden = await reader.PutAsJsonAsync($"{Actions}/switch", new AssistantSwitchRequest(false), TestContext.Current.CancellationToken);

        (switched.StatusCode, forbidden.StatusCode).ShouldBe((HttpStatusCode.NoContent, HttpStatusCode.Forbidden));
        await api.AgentSwitch.Received(1).SwitchAsync("ada", true);
        await api.AgentSwitch.DidNotReceive().SwitchAsync("ada", false);
    }
}
