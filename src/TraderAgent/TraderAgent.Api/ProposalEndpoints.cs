using System.Security.Claims;
using HttpApiConventions;
using Microsoft.AspNetCore.Http.HttpResults;
using TraderAgent.Entities;
using TraderAgent.UseCases;

namespace TraderAgent.Api;

public sealed record ProposedMarksResponse(string UnderlyingSymbol, DateOnly ExpiryDate, decimal AtTheMoneyShift, decimal SkewShift);

public sealed record ProposalResponse(
    Guid Id,
    [property: WordsOf<DeskAction>] string Action,
    Guid? RequestId,
    decimal? Value,
    string Why,
    [property: WordsOf<ProposalStatus>] string Status,
    bool RanAlone,
    DateTimeOffset ProposedAt,
    DateTimeOffset ExpiresAt,
    ProposedMarksResponse? Marks = null)
{
    public static ProposalResponse Of(ActionProposal proposal) =>
        new(
            proposal.Id,
            proposal.Proposed.Action.ToString(),
            proposal.Proposed.RequestId,
            proposal.Proposed.Value,
            proposal.Proposed.Why,
            proposal.Status.ToString(),
            proposal.RanAlone,
            proposal.ProposedAt,
            proposal.ExpiresAt,
            proposal.Proposed.Marks is { } marks ? new ProposedMarksResponse(marks.UnderlyingSymbol, marks.ExpiryDate, marks.AtTheMoneyShift, marks.SkewShift) : null);
}

public sealed record DecisionResponse(string Outcome, ProposalResponse? Proposal);

public sealed record ActionSettingResponse(
    [property: WordsOf<DeskAction>] string Action,
    [property: WordsOf<ActionAutonomy>] string Autonomy,
    decimal Bound,
    [property: WordsOf<ActionAutonomy>] string MostAutonomy,
    decimal MostBound)
{
    public static ActionSettingResponse Of(DeskAction action, AgentPolicy policy)
    {
        var (setting, ceiling) = (policy.SettingOf(action), policy.CeilingOf(action));
        return new ActionSettingResponse(action.ToString(), setting.Autonomy.ToString(), setting.Bound, ceiling.Autonomy.ToString(), ceiling.Bound);
    }
}

public sealed record AssistantActionsResponse(bool IsSwitchedOff, [property: WordsOf<DeskAction>] IReadOnlyList<string> OfferedActions, IReadOnlyList<ActionSettingResponse> Settings, IReadOnlyList<ProposalResponse> Proposals);

public sealed record AssistantSwitchRequest(bool IsSwitchedOff);

public sealed record ActionSettingRequest(string? Action, string? Autonomy, decimal Bound = 0)
{
    public KeyValuePair<DeskAction, ActionSetting>? Chosen() =>
        Enum.GetValues<DeskAction>().Cast<DeskAction?>().SingleOrDefault(known => known.ToString() == Action) is { } action
        && Enum.GetValues<ActionAutonomy>().Cast<ActionAutonomy?>().SingleOrDefault(known => known.ToString() == Autonomy) is { } autonomy
            ? KeyValuePair.Create(action, new ActionSetting(autonomy, Bound))
            : null;
}

public sealed record AssistantSettingsRequest(IReadOnlyList<ActionSettingRequest?>? Settings);

public sealed record ActionReviewResponse([property: WordsOf<DeskAction>] string Action, int Proposed, int Accepted, int Rejected, int Unanswered, int OutOfDate, int RanAlone)
{
    public static ActionReviewResponse Of(ActionReview review) =>
        new(review.Action.ToString(), review.Proposed, review.Accepted, review.Rejected, review.Unanswered, review.OutOfDate, review.RanAlone);
}

public sealed record DayOfTokensResponse(DateOnly Day, long Tokens);

public sealed record AssistantReviewResponse(IReadOnlyList<DayOfTokensResponse> Tokens, IReadOnlyList<ActionReviewResponse> Actions);

public static class ProposalEndpoints
{
    public static IEndpointRouteBuilder MapProposalEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var actions = endpoints.MapGroup("/assistant/actions").WithTags("Actions of the desk assistant").RequireScope(TraderAgentApiScopes.Ask);
        actions.MapGet("/", DescribeAsync)
            .WithName("describeAssistantActions")
            .WithSummary("Tell which actions the assistant may propose, whether the trader switched them off, and its latest proposals, newest first.");
        actions.MapGet("/review", ReviewAsync)
            .WithName("reviewAssistant")
            .WithSummary("Tell what the signed-in trader did with the proposals of the assistant and the tokens it spent each day, over at most 30 days, today included.");
        actions.MapPut("/switch", SwitchAsync)
            .WithName("switchAssistantActions")
            .WithSummary("Switch every action of the assistant off at once for the signed-in trader, or on again; it still answers questions.");
        actions.MapPut("/settings", ChooseAsync)
            .WithName("chooseAssistantSettings")
            .WithSummary("Choose what the assistant may do for the signed-in trader, never beyond what the desk allows; an action left out goes back to being proposed.");
        actions.MapPost("/{proposalId:guid}/approval", ApproveAsync)
            .WithName("approveAssistantProposal")
            .WithSummary("Approve a proposal: it runs once, unless it expired or the request changed since it was proposed.");
        actions.MapPost("/{proposalId:guid}/rejection", RejectAsync)
            .WithName("rejectAssistantProposal")
            .WithSummary("Reject a proposal: it never runs.");
        return endpoints;
    }

    private static async Task<Results<Ok<AssistantActionsResponse>, ForbidHttpResult>> DescribeAsync(ClaimsPrincipal user, DecideProposal deciding, TraderPolicies policies, IAgentSwitch agentSwitch)
    {
        if (AssistantEndpoints.TraderOf(user) is not { } trader)
        {
            return TypedResults.Forbid();
        }

        var policy = await policies.OfAsync(trader.Id);
        return TypedResults.Ok(new AssistantActionsResponse(
            await agentSwitch.IsOffAsync(trader.Id),
            [.. policy.OfferedActions.Select(action => action.ToString())],
            [.. policy.OpenedByTheDesk.Select(action => ActionSettingResponse.Of(action, policy))],
            [.. (await deciding.LatestAsync(trader.Id)).Select(ProposalResponse.Of)]));
    }

    private static async Task<Results<Ok<AssistantReviewResponse>, ValidationProblem, ForbidHttpResult>> ReviewAsync(ClaimsPrincipal user, ReviewAssistant reviewing, int days = 7)
    {
        if (AssistantEndpoints.TraderOf(user) is not { } trader)
        {
            return TypedResults.Forbid();
        }

        if (days is < 1 or > ReviewAssistant.MostDays)
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["days"] = [$"A review covers 1 to {ReviewAssistant.MostDays} days."] });
        }

        var review = await reviewing.OfAsync(trader.Id, days);
        return TypedResults.Ok(new AssistantReviewResponse(
            [.. review.Tokens.Select(spent => new DayOfTokensResponse(spent.Day, spent.Tokens))],
            [.. review.Actions.Select(ActionReviewResponse.Of)]));
    }

    private static async Task<Results<NoContent, ValidationProblem, ForbidHttpResult>> ChooseAsync(AssistantSettingsRequest request, ClaimsPrincipal user, TraderPolicies policies)
    {
        if (AssistantEndpoints.TraderOf(user) is not { } trader)
        {
            return TypedResults.Forbid();
        }

        KeyValuePair<DeskAction, ActionSetting>?[] chosen = [.. (request.Settings ?? []).Select(setting => setting?.Chosen())];
        if (request.Settings is null || chosen.Contains(null) || chosen.DistinctBy(setting => setting?.Key).Count() != chosen.Length)
        {
            return Refused("Each setting names a different action and an autonomy: Off, Propose, Bounded or Auto.");
        }

        var beyondTheDesk = await policies.ChooseAsync(trader, chosen.OfType<KeyValuePair<DeskAction, ActionSetting>>().ToDictionary());
        return beyondTheDesk.Count == 0 ? TypedResults.NoContent() : Refused($"Beyond what the desk allows: {string.Join(", ", beyondTheDesk)}.");
    }

    private static ValidationProblem Refused(string why) => TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["settings"] = [why] });

    private static async Task<Results<NoContent, ForbidHttpResult>> SwitchAsync(AssistantSwitchRequest request, ClaimsPrincipal user, IAgentSwitch agentSwitch)
    {
        if (AssistantEndpoints.TraderOf(user) is not { } trader)
        {
            return TypedResults.Forbid();
        }

        await agentSwitch.SwitchAsync(trader.Id, request.IsSwitchedOff);
        return TypedResults.NoContent();
    }

    private static async Task<Results<Ok<DecisionResponse>, NotFound, ForbidHttpResult>> ApproveAsync(Guid proposalId, ClaimsPrincipal user, DecideProposal deciding) =>
        AssistantEndpoints.TraderOf(user) is not { } trader ? TypedResults.Forbid()
        : await deciding.ApproveAsync(trader, proposalId) is { } answer ? TypedResults.Ok(new DecisionResponse(answer.Kind.ToString(), answer.Proposal is { } proposal ? ProposalResponse.Of(proposal) : null))
        : TypedResults.NotFound();

    private static async Task<Results<Ok<ProposalResponse>, NotFound, ForbidHttpResult>> RejectAsync(Guid proposalId, ClaimsPrincipal user, DecideProposal deciding) =>
        AssistantEndpoints.TraderOf(user) is not { } trader ? TypedResults.Forbid()
        : await deciding.RejectAsync(trader.Id, proposalId) is { } proposal ? TypedResults.Ok(ProposalResponse.Of(proposal))
        : TypedResults.NotFound();
}
