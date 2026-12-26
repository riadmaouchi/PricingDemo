using System.Net;
using System.Net.Http.Headers;
using NSubstitute;
using TraderAgent.Entities;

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

        (described.IsSwitchedOff, described.OfferedActions.ShouldHaveSingleItem()).ShouldBe((true, "PullPrice"));
        described.Proposals.ShouldHaveSingleItem().ShouldBe(new ProposalResponse(proposal.Id, "PullPrice", Request, null, "Deribit is silent", "Waiting", false, proposal.ProposedAt, proposal.ExpiresAt));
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
