using Positions.Entities;

namespace Positions.UseCases;

public readonly record struct OptionChainOfTheDesk(string UnderlyingSymbol, DateOnly ExpiryDate);

public readonly record struct OptionTerms(decimal Strike, OptionRight Right);

public interface IRecordedOptionPrices
{
    Task<IReadOnlyDictionary<OptionTerms, decimal>> PricesAtAsync(OptionChainOfTheDesk chain, DateTimeOffset at, CancellationToken cancellationToken);
}

public sealed class MeasureDeskResult(IPositionBook book, IRecordedOptionPrices recordedPrices)
{
    private const int ChainsReadAtOnce = 4;

    public async Task<IReadOnlyList<UnderlyingResult>> MeasureAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        var movements = await book.ListMovementsAsync(from, to, cancellationToken);
        var pricesAtStart = await PricesOfAsync(movements.Where(movement => movement.QuantityAtStart != 0), from, cancellationToken);
        var pricesAtEnd = await PricesOfAsync(movements.Where(movement => movement.QuantityAtEnd != 0), to, cancellationToken);
        return UnderlyingResult.Of(movements.Select(movement => (
            movement.Option.UnderlyingSymbol,
            movement.ResultBetween(PriceIn(pricesAtStart, movement.Option), PriceIn(pricesAtEnd, movement.Option)))));
    }

    private async Task<Dictionary<OptionChainOfTheDesk, IReadOnlyDictionary<OptionTerms, decimal>>> PricesOfAsync(
        IEnumerable<OptionMovement> held, DateTimeOffset at, CancellationToken cancellationToken)
    {
        var prices = new Dictionary<OptionChainOfTheDesk, IReadOnlyDictionary<OptionTerms, decimal>>();
        foreach (var chains in held.Select(movement => ChainOf(movement.Option)).Distinct().Chunk(ChainsReadAtOnce))
        {
            var read = await Task.WhenAll(chains.Select(chain => recordedPrices.PricesAtAsync(chain, at, cancellationToken)));
            foreach (var (chain, pricesOfTheChain) in chains.Zip(read))
            {
                prices.Add(chain, pricesOfTheChain);
            }
        }

        return prices;
    }

    private static decimal? PriceIn(Dictionary<OptionChainOfTheDesk, IReadOnlyDictionary<OptionTerms, decimal>> prices, PositionedOption option) =>
        prices.TryGetValue(ChainOf(option), out var chain) && chain.TryGetValue(new OptionTerms(option.Strike, option.Right), out var price) ? price : null;

    private static OptionChainOfTheDesk ChainOf(PositionedOption option) => new(option.UnderlyingSymbol, option.ExpiryDate);
}
