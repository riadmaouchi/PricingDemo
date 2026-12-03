using Instruments.Contracts;
using Messaging;
using Pricing.Contracts;

namespace Pricing.Adapters.MessageHandlers;

public sealed class OptionChainRevisedHandler(IGrainFactory grainFactory) : IMessageHandler<OptionChainRevised>
{
    public async ValueTask HandleAsync(OptionChainRevised message, CancellationToken cancellationToken)
    {
        if (message.AddedContracts == 0)
        {
            return;
        }

        await grainFactory.GetGrain<IOptionChainGrain>(OptionChainGrainKey.For(message.UnderlyingSymbol, message.ExpiryDate)).RefreshListedChainAsync();
    }
}
