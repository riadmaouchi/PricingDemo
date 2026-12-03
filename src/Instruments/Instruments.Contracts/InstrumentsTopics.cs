using Messaging;

namespace Instruments.Contracts;

public static class InstrumentsTopics
{
    public static readonly Topic OptionChainListed = new("instruments.option-chain-listed", DeliveryGuarantee.Durable);
    public static readonly Topic OptionChainRevised = new("instruments.option-chain-revised", DeliveryGuarantee.Durable);
}
