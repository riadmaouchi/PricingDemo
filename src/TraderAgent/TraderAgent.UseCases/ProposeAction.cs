using TraderAgent.Entities;

namespace TraderAgent.UseCases;

public enum ActionAnswerKind
{
    Done,
    WaitsForTheTrader,
    AgentSwitchedOff,
    ActionTurnedOff,
    DeskHalted,
    UnknownRequest,
    UnknownChain,
    NotPossibleNow,
    ChangesNothing,
    RefusedByTheDesk,
    TooManyActions,
}

public sealed record ActionAnswer(ActionAnswerKind Kind, ActionProposal? Proposal = null);

public sealed class ProposeAction(IDeskControls desk, IActionProposals proposals, IAgentSwitch agentSwitch, TraderPolicies policies, AgentActionRules rules, TimeProvider timeProvider)
{
    public const int MostCharactersOfAReason = 500;

    public Task<ActionAnswer> HaltTheDeskAsync(AssistedTrader trader, string why) =>
        DecideAsync(trader, new ProposedAction(DeskAction.HaltDesk, null, null, 0, 0, Shortened(why)));

    public Task<ActionAnswer> PullAsync(AssistedTrader trader, Guid requestId, string why) =>
        OnRequestAsync(trader, requestId, request => request.CanBePulled ? ActionOn(DeskAction.PullPrice, requestId, null, 0, request, why) : null);

    public Task<ActionAnswer> ResumeAsync(AssistedTrader trader, Guid requestId, string why) =>
        OnRequestAsync(trader, requestId, request => request.CanBeResumed ? ActionOn(DeskAction.ResumePrice, requestId, null, 0, request, why) : null);

    public Task<ActionAnswer> SetHalfSpreadAsync(AssistedTrader trader, Guid requestId, int halfSpreadInTicks, string why) =>
        OnRequestAsync(trader, requestId, request =>
            request is { CanBePriced: true, IsPricedAutomatically: true } && halfSpreadInTicks >= 1
                ? ActionOn(
                    halfSpreadInTicks > request.HalfSpreadInTicks ? DeskAction.WidenSpread : DeskAction.NarrowSpread,
                    requestId,
                    halfSpreadInTicks,
                    Math.Abs(halfSpreadInTicks - request.HalfSpreadInTicks),
                    request,
                    why)
                : null);

    public Task<ActionAnswer> ShiftVolatilityAsync(AssistedTrader trader, Guid requestId, decimal volatilityPoints, string why) =>
        OnRequestAsync(trader, requestId, request =>
            request.CanBePriced
                ? ActionOn(DeskAction.ShiftVolatility, requestId, volatilityPoints, Math.Abs(volatilityPoints - (decimal)request.VolatilityShiftInPoints), request, why)
                : null);

    public async Task<ActionAnswer> ChangeMarksAsync(AssistedTrader trader, ProposedMarks marks, string why)
    {
        if (await desk.DescribeMarksAsync(marks.UnderlyingSymbol, marks.ExpiryDate) is not { } held)
        {
            return new ActionAnswer(ActionAnswerKind.UnknownChain);
        }

        var change = decimal.Max(Math.Abs(marks.AtTheMoneyShift - held.AtTheMoneyShift), Math.Abs(marks.SkewShift - held.SkewShift));
        return change == 0
            ? new ActionAnswer(ActionAnswerKind.ChangesNothing)
            : await DecideAsync(trader, new ProposedAction(DeskAction.ChangeDeskMarks, null, null, change, held.Version, Shortened(why), marks));
    }

    private async Task<ActionAnswer> OnRequestAsync(AssistedTrader trader, Guid requestId, Func<ControlledRequest, ProposedAction?> actionOn) =>
        await desk.DescribeRequestAsync(requestId) is not { } request ? new ActionAnswer(ActionAnswerKind.UnknownRequest)
        : actionOn(request) is not { } action ? new ActionAnswer(ActionAnswerKind.NotPossibleNow)
        : action is { Value: not null, Size: 0 } ? new ActionAnswer(ActionAnswerKind.ChangesNothing)
        : await DecideAsync(trader, action);

    private async Task<ActionAnswer> DecideAsync(AssistedTrader trader, ProposedAction action)
    {
        var condition = new DeskCondition(await agentSwitch.IsOffAsync(trader.Id), await desk.IsDeskHaltedAsync());
        var ruling = (await policies.OfAsync(trader.Id)).RulingOn(action.Action, action.Size, condition);
        if (RefusalOf(ruling) is { } refusal)
        {
            return new ActionAnswer(refusal);
        }

        if (action.Action.CanWait() && await IsTooFastAsync(trader.Id, action))
        {
            return new ActionAnswer(ActionAnswerKind.TooManyActions);
        }

        var proposal = ActionProposal.Of(Guid.CreateVersion7(timeProvider.GetUtcNow()), trader.Id, action, timeProvider.GetUtcNow(), rules.ApprovalTimeout);
        if (ruling == ActionRuling.WaitsForTheTrader)
        {
            await proposals.KeepAsync(proposal);
            return new ActionAnswer(ActionAnswerKind.WaitsForTheTrader, proposal);
        }

        var running = proposal.RunningAlone();
        await proposals.KeepAsync(running);
        var ran = await proposals.RunOnTheDeskAsync(desk, running, trader.AsAuthor);
        return new ActionAnswer(ran.Status == ProposalStatus.Done ? ActionAnswerKind.Done : ActionAnswerKind.RefusedByTheDesk, ran);
    }

    private async Task<bool> IsTooFastAsync(string trader, ProposedAction action)
    {
        var now = timeProvider.GetUtcNow();
        var latest = await proposals.LatestAsync(trader);
        return latest.Count(proposal => now - proposal.ProposedAt < TimeSpan.FromMinutes(1)) >= rules.MostActionsPerMinute
            || latest.Any(proposal => action.ConcernsTheSameAs(proposal.Proposed) && now - proposal.ProposedAt < rules.PauseBetweenActionsOnARequest);
    }

    public static ActionAnswerKind? RefusalOf(ActionRuling ruling) => ruling switch
    {
        ActionRuling.AgentSwitchedOff => ActionAnswerKind.AgentSwitchedOff,
        ActionRuling.ActionTurnedOff => ActionAnswerKind.ActionTurnedOff,
        ActionRuling.DeskHalted => ActionAnswerKind.DeskHalted,
        _ => null,
    };

    private static ProposedAction ActionOn(DeskAction action, Guid requestId, decimal? value, decimal size, ControlledRequest request, string why) =>
        new(action, requestId, value, size, request.Version, Shortened(why));

    private static string Shortened(string why) => why.Length <= MostCharactersOfAReason ? why : why[..MostCharactersOfAReason];
}
