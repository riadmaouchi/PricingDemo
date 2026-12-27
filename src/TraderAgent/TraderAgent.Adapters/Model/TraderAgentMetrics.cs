using System.Diagnostics.Metrics;
using Microsoft.Extensions.AI;
using TraderAgent.Entities;
using TraderAgent.UseCases;

namespace TraderAgent.Adapters.Model;

public sealed class TraderAgentMetrics
{
    public const string MeterName = "TraderAgent";

    private readonly Counter<long> tokens;
    private readonly Counter<long> actions;
    private readonly Counter<long> refusals;
    private readonly Counter<long> events;
    private long switchedOff;

    public TraderAgentMetrics(IMeterFactory meterFactory)
    {
        var meter = meterFactory.Create(MeterName);
        tokens = meter.CreateCounter<long>("desk.agent.tokens", "{token}", "Tokens the agent of each trader spent, by model and kind.");
        actions = meter.CreateCounter<long>("desk.agent.actions", "{action}", "Actions the agent proposed or ran alone, by action, outcome and whether a trader approved them.");
        refusals = meter.CreateCounter<long>("desk.agent.refusals", "{refusal}", "Actions the agent asked for and was refused before any proposal, by tool and reason.");
        events = meter.CreateCounter<long>("desk.agent.events", "{event}", "Desk events the agent was told without being asked, by kind.");
        meter.CreateObservableCounter("desk.agent.switched-off", () => Interlocked.Read(ref switchedOff), "{stop}", "Times a trader stopped every action of the agent; reported from zero, so that the first one is seen.");
    }

    public void Count(string trader, string model, UsageDetails usage)
    {
        var cached = usage.CachedInputTokenCount ?? 0;
        Add(trader, model, "input", (usage.InputTokenCount ?? 0) - cached);
        Add(trader, model, "cached-input", cached);
        Add(trader, model, "output", usage.OutputTokenCount ?? 0);
    }

    public void CountUnreported(string trader, string model, long unreportedOutput) => Add(trader, model, "unreported-output", unreportedOutput);

    public void Count(ActionProposal proposal) =>
        actions.Add(1, new("action", proposal.Proposed.Action.ToString()), new("outcome", proposal.Status.ToString()), new("alone", proposal.RanAlone));

    public void Count(DeskEvent told) => events.Add(1, new KeyValuePair<string, object?>("kind", told.Kind.ToString()));

    public void CountSwitchedOff() => Interlocked.Increment(ref switchedOff);

    public void CountRefusal(string tool, ActionAnswerKind reason) => refusals.Add(1, new("tool", tool), new("reason", reason.ToString()));

    private void Add(string trader, string model, string kind, long count)
    {
        if (count > 0)
        {
            tokens.Add(count, new("trader", trader), new("model", model), new("kind", kind));
        }
    }
}
