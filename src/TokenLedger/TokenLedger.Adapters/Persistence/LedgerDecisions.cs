using Messaging.Outbox;
using RequestHistory.Contracts;
using TokenLedger.Entities;

namespace TokenLedger.Adapters.Persistence;

internal static class LedgerDecisions
{
    public static void Tell(this IOutbox outbox, LedgerDecision decision) =>
        outbox.Enqueue(
            DeskDecisionTopics.DecisionsTaken,
            decision.AccountId,
            new DeskDecisionTaken(Guid.CreateVersion7(), decision.DecidedAt, decision.DecidedBy, decision.Kind, null, null, decision.Before, decision.After, decision.Reason));
}
