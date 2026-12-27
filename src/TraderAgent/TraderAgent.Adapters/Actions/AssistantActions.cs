using System.ComponentModel;
using TraderAgent.Adapters.Model;
using TraderAgent.Adapters.Readings;
using TraderAgent.Entities;
using TraderAgent.UseCases;

namespace TraderAgent.Adapters.Actions;

public sealed class AssistantActions(ProposeAction proposing, AssistedTrader trader, TraderAgentMetrics metrics) : IDisposable
{
    public const string ProposePull = "propose_pull";
    public const string ProposeResume = "propose_resume";
    public const string ProposeHalfSpread = "propose_half_spread";
    public const string ProposeVolatilityShift = "propose_volatility_shift";
    public const string ProposeDeskMarks = "propose_desk_marks";
    public const string ProposeDeskHalt = "propose_desk_halt";

    private const string RequestIdentifier = "Identifier of the request, as describe_requests gives it.";
    private const string Reason = "Why, in one or two sentences with the figures that support it: the trader reads it before deciding.";

    private readonly ActionsOfATurn actions = new();

    public static bool IsOffered(string name, AgentPolicy policy) => name switch
    {
        ProposePull => policy.OfferedActions.Contains(DeskAction.PullPrice),
        ProposeResume => policy.OfferedActions.Contains(DeskAction.ResumePrice),
        ProposeHalfSpread => policy.OfferedActions.Contains(DeskAction.WidenSpread) || policy.OfferedActions.Contains(DeskAction.NarrowSpread),
        ProposeVolatilityShift => policy.OfferedActions.Contains(DeskAction.ShiftVolatility),
        ProposeDeskMarks => policy.OfferedActions.Contains(DeskAction.ChangeDeskMarks),
        ProposeDeskHalt => policy.OfferedActions.Contains(DeskAction.HaltDesk),
        _ => false,
    };

    [DisplayName(ProposePull)]
    [Description("Propose to withdraw the price of a request: its client cannot trade until it is resumed.")]
    public Task<string> PullAsync([Description(RequestIdentifier)] string requestId, [Description(Reason)] string why) =>
        AnswerAsync(ProposePull, () => proposing.PullAsync(trader, RequestOf(requestId), why));

    [DisplayName(ProposeResume)]
    [Description("Propose to quote again a request whose price was withdrawn.")]
    public Task<string> ResumeAsync([Description(RequestIdentifier)] string requestId, [Description(Reason)] string why) =>
        AnswerAsync(ProposeResume, () => proposing.ResumeAsync(trader, RequestOf(requestId), why));

    [DisplayName(ProposeHalfSpread)]
    [Description("Propose the half spread of a request priced automatically, in ticks of its option; the skew is kept.")]
    public Task<string> SetHalfSpreadAsync(
        [Description(RequestIdentifier)] string requestId,
        [Description("New half spread in ticks, at least 1: the whole value, not the change.")] int halfSpreadInTicks,
        [Description(Reason)] string why) =>
        AnswerAsync(ProposeHalfSpread, () => proposing.SetHalfSpreadAsync(trader, RequestOf(requestId), halfSpreadInTicks, why));

    [DisplayName(ProposeVolatilityShift)]
    [Description("Propose the volatility shift of one request, in volatility points around the desk volatility.")]
    public Task<string> ShiftVolatilityAsync(
        [Description(RequestIdentifier)] string requestId,
        [Description("New shift in volatility points, 0 for none: the whole value, not the change.")] decimal volatilityPoints,
        [Description(Reason)] string why) =>
        AnswerAsync(ProposeVolatilityShift, () => proposing.ShiftVolatilityAsync(trader, RequestOf(requestId), volatilityPoints, why));

    [DisplayName(ProposeDeskMarks)]
    [Description("Propose the desk marks of one expiry: how far the volatility of the desk is from the market smile, in volatility points. They move the fair price of every option and request of that expiry, for the whole desk, for at most 24 hours. The desk refuses a large change made at once: move in steps of a few points. 0 and 0 go back to the market.")]
    public Task<string> ChangeMarksAsync(
        [Description("Underlying symbol, for example BTC or ETH.")] string underlyingSymbol,
        [Description("Expiry date formatted yyyy-MM-dd.")] string expiryDate,
        [Description("New at-the-money shift in volatility points, between -30 and 30: the whole value, not the change.")] decimal atTheMoneyShift,
        [Description("New skew shift in volatility points, between -20 and 20: the whole value, not the change.")] decimal skewShift,
        [Description(Reason)] string why) =>
        AnswerAsync(ProposeDeskMarks, () => proposing.ChangeMarksAsync(trader, new ProposedMarks(DeskReadings.SymbolOf(underlyingSymbol), DeskReadings.ExpiryOf(expiryDate), atTheMoneyShift, skewShift), why));

    [DisplayName(ProposeDeskHalt)]
    [Description("Propose to halt the whole desk: every open price is withdrawn and new requests are refused until a trader resumes it. Only for a failure that makes prices unsafe.")]
    public Task<string> HaltTheDeskAsync([Description(Reason)] string why) => AnswerAsync(ProposeDeskHalt, () => proposing.HaltTheDeskAsync(trader, why));

    public void Dispose() => actions.Dispose();

    private async Task<string> AnswerAsync(string tool, Func<Task<ActionAnswer>> propose)
    {
        var answer = await actions.TakeInTurnAsync(propose);
        if (answer.Proposal is null)
        {
            metrics.CountRefusal(tool, answer.Kind);
        }

        return ToldToTheModel(answer.Kind);
    }

    private static string ToldToTheModel(ActionAnswerKind kind) => kind switch
    {
        ActionAnswerKind.Done => "Done.",
        ActionAnswerKind.WaitsForTheTrader => "Shown to the trader, who approves or rejects it. Nothing has changed yet.",
        ActionAnswerKind.AgentSwitchedOff => "Refused: the trader switched the actions of the assistant off.",
        ActionAnswerKind.ActionTurnedOff => "Refused: the desk does not let the assistant do this.",
        ActionAnswerKind.DeskHalted => "Refused: the desk is halted, only a trader resumes it.",
        ActionAnswerKind.UnknownRequest => "Refused: the desk holds no such request.",
        ActionAnswerKind.UnknownChain => "Refused: the desk values no such expiry.",
        ActionAnswerKind.NotPossibleNow => "Refused: the request does not allow it in its present state.",
        ActionAnswerKind.ChangesNothing => "Refused: it is already that way.",
        ActionAnswerKind.TooManyActions => "Refused: too many actions in a short time. Do not try again in this answer.",
        _ => "Refused by the desk.",
    };

    private static Guid RequestOf(string requestId) =>
        Guid.TryParse(requestId, out var id) ? id : throw new ReadingUnavailableException("The request identifier must be the one describe_requests gives.");
}
