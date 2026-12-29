namespace Quoting.Entities;

public sealed class RequestDecisions
{
    public const int KeptDecisions = 100;
    public const int KeptLastLooks = 20;

    private readonly List<StreamDecision> taken = [];
    private readonly List<LastLookHit> lastLooks = [];

    public RequestDecisions()
    {
    }

    public RequestDecisions(IEnumerable<StreamDecision> taken, IEnumerable<LastLookHit> lastLooks)
    {
        this.taken.AddRange(taken);
        this.lastLooks.AddRange(lastLooks);
    }

    public IReadOnlyList<StreamDecision> Taken => taken;

    public IReadOnlyList<LastLookHit> LastLooks => lastLooks;

    public void Record(DateTimeOffset at, string decidedBy, StreamDecisionKind kind, string detail)
    {
        if (taken.Count == KeptDecisions)
        {
            taken.RemoveAt(1);
        }

        taken.Add(new StreamDecision(at, decidedBy, kind, detail));
    }

    public void RecordLastLook(LastLookHit hit)
    {
        if (lastLooks.Count == KeptLastLooks)
        {
            lastLooks.RemoveAt(0);
        }

        lastLooks.Add(hit);
    }
}
