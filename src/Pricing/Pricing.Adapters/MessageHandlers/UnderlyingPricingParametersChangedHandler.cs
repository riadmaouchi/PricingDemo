using Messaging;
using Pricing.Contracts;
using PricingParameters.Contracts;

namespace Pricing.Adapters.MessageHandlers;

public sealed class UnderlyingPricingParametersChangedHandler(IGrainFactory grainFactory) : IMessageHandler<UnderlyingPricingParametersChanged>
{
    public async ValueTask HandleAsync(UnderlyingPricingParametersChanged message, CancellationToken cancellationToken)
    {
        var parameters = message.Parameters;
        await grainFactory.GetGrain<IUnderlyingGrain>(parameters.UnderlyingSymbol).ApplyPricingParametersAsync(
            new UnderlyingPricingParametersUpdate(parameters.Volatility, parameters.RiskFreeRate, parameters.DividendYield, parameters.Version, parameters.ForcesVolatility, parameters.ForcesCarry));
    }
}
