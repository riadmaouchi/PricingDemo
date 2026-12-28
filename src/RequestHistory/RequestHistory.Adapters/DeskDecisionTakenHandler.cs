using Messaging;
using RequestHistory.Contracts;
using RequestHistory.Entities;
using RequestHistory.UseCases;

namespace RequestHistory.Adapters;

public sealed class DeskDecisionTakenHandler(ArchiveDeskDecision archiving) : IMessageHandler<DeskDecisionTaken>
{
    public async ValueTask HandleAsync(DeskDecisionTaken message, CancellationToken cancellationToken) =>
        await archiving.ArchiveAsync(
            new DeskDecision(
                message.DecisionId,
                message.DecidedAt,
                message.DecidedBy,
                message.Kind,
                message.UnderlyingSymbol,
                message.ExpiryDate,
                message.Before,
                message.After,
                message.Reason),
            cancellationToken);
}
