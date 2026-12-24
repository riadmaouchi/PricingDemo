using System.Diagnostics.Metrics;
using Microsoft.Extensions.AI;

namespace TraderAgent.Adapters.Model;

public sealed class TraderAgentMetrics
{
    public const string MeterName = "TraderAgent";

    private readonly Counter<long> tokens;

    public TraderAgentMetrics(IMeterFactory meterFactory) =>
        tokens = meterFactory.Create(MeterName).CreateCounter<long>("desk.agent.tokens", "{token}", "Tokens the agent of each trader spent, by model and kind.");

    public void Count(string trader, string model, UsageDetails usage)
    {
        var cached = usage.CachedInputTokenCount ?? 0;
        Add(trader, model, "input", (usage.InputTokenCount ?? 0) - cached);
        Add(trader, model, "cached-input", cached);
        Add(trader, model, "output", usage.OutputTokenCount ?? 0);
    }

    public void CountUnreported(string trader, string model, long unreportedOutput) => Add(trader, model, "unreported-output", unreportedOutput);

    private void Add(string trader, string model, string kind, long count)
    {
        if (count > 0)
        {
            tokens.Add(count, new("trader", trader), new("model", model), new("kind", kind));
        }
    }
}
