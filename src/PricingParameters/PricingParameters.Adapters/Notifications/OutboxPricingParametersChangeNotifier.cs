using Messaging.Outbox;
using PricingParameters.Contracts;
using PricingParameters.Entities;
using PricingParameters.UseCases;

namespace PricingParameters.Adapters.Notifications;

public sealed class OutboxPricingParametersChangeNotifier(IOutbox outbox) : IPricingParametersChangeNotifier
{
    public void NotifyChanged(UnderlyingPricingParameters parameters) =>
        outbox.Enqueue(
            PricingParametersTopics.UnderlyingPricingParametersChanged,
            parameters.UnderlyingSymbol,
            new UnderlyingPricingParametersChanged(parameters.ToDescription()));
}
