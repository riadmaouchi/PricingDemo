using Messaging;
using Positions.Entities;
using Positions.UseCases;
using Quoting.Contracts;

namespace Positions.Adapters.Reconciliation;

public sealed class QuoteRequestSettledHandler(ISettledTrades settledTrades) : IMessageHandler<QuoteRequestSettled>
{
    public async ValueTask HandleAsync(QuoteRequestSettled message, CancellationToken cancellationToken)
    {
        if (LegsOf(message) is { Count: > 0 } legs)
        {
            await settledTrades.RecordAsync(legs, cancellationToken);
        }
    }

    public static IReadOnlyList<SettledTradeLeg> LegsOf(QuoteRequestSettled settled)
    {
        if (settled is not { TradeId: not null, TradeSide: { } packageSide })
        {
            return [];
        }

        var clientBuysThePackage = IsBoughtByTheClient(packageSide);
        return
        [
            .. settled.Legs.Select(leg =>
            {
                var clientBuysTheLeg = clientBuysThePackage == IsBoughtByTheClient(leg.Direction);
                var quantity = settled.Quantity * leg.Ratio;
                return new SettledTradeLeg(settled.RequestId, leg.OptionId, clientBuysTheLeg ? -quantity : quantity, settled.SettledAt);
            }),
        ];
    }

    private static bool IsBoughtByTheClient(string clientSide) => BookedTrade.DeskSideOpposite(clientSide) == DeskSide.Sell;
}
