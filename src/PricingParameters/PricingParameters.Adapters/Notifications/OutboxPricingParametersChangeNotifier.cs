using Messaging.Outbox;
using PricingParameters.Contracts;
using PricingParameters.Entities;
using PricingParameters.UseCases;
using RequestHistory.Contracts;

namespace PricingParameters.Adapters.Notifications;

public sealed class OutboxPricingParametersChangeNotifier(IOutbox outbox) : IPricingParametersChangeNotifier
{
    public void NotifyChanged(UnderlyingPricingParameters parameters) =>
        outbox.Enqueue(
            PricingParametersTopics.UnderlyingPricingParametersChanged,
            parameters.UnderlyingSymbol,
            new UnderlyingPricingParametersChanged(parameters.ToDescription()));

    public void NotifyDecided(TraderPricingDecision decision) =>
        outbox.Enqueue(
            DeskDecisionTopics.DecisionsTaken,
            decision.UnderlyingSymbol,
            new DeskDecisionTaken(
                Guid.CreateVersion7(),
                decision.DecidedAt,
                decision.DecidedBy,
                decision.Kind,
                decision.UnderlyingSymbol,
                decision.ExpiryDate,
                decision.Before,
                decision.After,
                decision.Reason));
}
