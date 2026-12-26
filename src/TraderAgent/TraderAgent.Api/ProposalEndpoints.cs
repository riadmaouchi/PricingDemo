using System.Security.Claims;
using HttpApiConventions;
using Microsoft.AspNetCore.Http.HttpResults;
using TraderAgent.Entities;
using TraderAgent.UseCases;

namespace TraderAgent.Api;

public sealed record ProposalResponse(
    Guid Id,
    string Action,
    Guid? RequestId,
    decimal? Value,
    string Why,
    string Status,
    bool RanAlone,
    DateTimeOffset ProposedAt,
    DateTimeOffset ExpiresAt)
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
            proposal.ExpiresAt);
}

public sealed record DecisionResponse(string Outcome, ProposalResponse? Proposal);

public sealed record AssistantActionsResponse(bool IsSwitchedOff, IReadOnlyList<string> OfferedActions, IReadOnlyList<ProposalResponse> Proposals);

public sealed record AssistantSwitchRequest(bool IsSwitchedOff);

public static class ProposalEndpoints
{
    public static IEndpointRouteBuilder MapProposalEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var actions = endpoints.MapGroup("/assistant/actions").WithTags("Actions of the desk assistant").RequireScope(TraderAgentApiScopes.Ask);
        actions.MapGet("/", DescribeAsync)
            .WithName("describeAssistantActions")
            .WithSummary("Tell which actions the assistant may propose, whether the trader switched them off, and its latest proposals, newest first.");
        actions.MapPut("/switch", SwitchAsync)
            .WithName("switchAssistantActions")
            .WithSummary("Switch every action of the assistant off at once for the signed-in trader, or on again; it still answers questions.");
        actions.MapPost("/{proposalId:guid}/approval", ApproveAsync)
            .WithName("approveAssistantProposal")
            .WithSummary("Approve a proposal: it runs once, unless it expired or the request changed since it was proposed.");
        actions.MapPost("/{proposalId:guid}/rejection", RejectAsync)
            .WithName("rejectAssistantProposal")
            .WithSummary("Reject a proposal: it never runs.");
        return endpoints;
    }

    private static async Task<Results<Ok<AssistantActionsResponse>, ForbidHttpResult>> DescribeAsync(ClaimsPrincipal user, DecideProposal deciding, ProposeAction proposing, IAgentSwitch agentSwitch) =>
        AssistantEndpoints.TraderOf(user) is { } trader
            ? TypedResults.Ok(new AssistantActionsResponse(
                await agentSwitch.IsOffAsync(trader.Id),
                [.. proposing.Policy.OfferedActions.Select(action => action.ToString())],
                [.. (await deciding.LatestAsync(trader.Id)).Select(ProposalResponse.Of)]))
            : TypedResults.Forbid();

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
