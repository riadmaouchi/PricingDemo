using System.Security.Cryptography;

namespace Quoting.Entities;

public sealed record StrategyLeg(QuotedOption Option, int Ratio, ClientSide Direction)
{
    public int Sign => Direction == ClientSide.Buy ? 1 : -1;

    public string Describe(bool namesItsExpiry)
    {
        var sign = Direction == ClientSide.Buy ? "+" : "-";
        return namesItsExpiry
            ? FormattableString.Invariant($"{sign}{Ratio} {Option.ExpiryDate:yyyy-MM-dd} {Option.Strike} {Option.Right}")
            : FormattableString.Invariant($"{sign}{Ratio} {Option.Strike} {Option.Right}");
    }
}

public sealed record LegFill(Guid LegTradeId, QuotedOption Option, ClientSide Side, decimal Quantity, decimal Price);

public sealed record LegQuote(Guid OptionId, decimal Bid, decimal Ask);

public sealed class QuotedStrategy
{
    public const int MaximumLegs = 4;
    public const int MaximumRatio = 10;

    private QuotedStrategy(string name, IReadOnlyList<StrategyLeg> legs)
    {
        Name = name;
        Legs = legs;
    }

    public string Name { get; }

    public IReadOnlyList<StrategyLeg> Legs { get; }

    public bool IsSingleOption => Legs.Count == 1;

    public QuotedOption FirstOption => Legs[0].Option;

    public bool SpansSeveralExpiries => Legs.Select(leg => leg.Option.ExpiryDate).Distinct().Count() > 1;

    public IReadOnlyList<(string UnderlyingSymbol, DateOnly ExpiryDate)> ChainsOfItsLegs() =>
        [.. Legs.Select(leg => (leg.Option.UnderlyingSymbol, leg.Option.ExpiryDate)).Distinct()];

    public string Describe()
    {
        var first = FirstOption;
        if (IsSingleOption)
        {
            return FormattableString.Invariant($"{first.UnderlyingSymbol} {first.ExpiryDate:yyyy-MM-dd} {first.Strike} {first.Right}");
        }

        var legs = string.Join(" ", Legs.Select(leg => leg.Describe(SpansSeveralExpiries)));
        return SpansSeveralExpiries
            ? FormattableString.Invariant($"{Name} {first.UnderlyingSymbol} {legs}")
            : FormattableString.Invariant($"{Name} {first.UnderlyingSymbol} {first.ExpiryDate:yyyy-MM-dd} {legs}");
    }

    public static QuotedStrategy OfOneOption(QuotedOption option) => new("Option", [new StrategyLeg(option, 1, ClientSide.Buy)]);

    public static QuotedStrategy Of(string name, IReadOnlyList<StrategyLeg> legs)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("A strategy has a name.", nameof(name));
        }

        if (legs.Count is < 2 or > MaximumLegs)
        {
            throw new ArgumentException($"A strategy has between 2 and {MaximumLegs} legs.", nameof(legs));
        }

        if (legs.Any(leg => leg.Ratio is < 1 or > MaximumRatio))
        {
            throw new ArgumentException($"Each leg has a ratio between 1 and {MaximumRatio}.", nameof(legs));
        }

        if (legs.Select(leg => leg.Option.UnderlyingSymbol).Distinct().Count() != 1)
        {
            throw new ArgumentException("Every leg of a strategy is on the same underlying.", nameof(legs));
        }

        if (legs.Select(leg => leg.Option.OptionId).Distinct().Count() != legs.Count)
        {
            throw new ArgumentException("A strategy does not repeat an option.", nameof(legs));
        }

        return new QuotedStrategy(name.Trim(), [.. legs]);
    }

    public OptionPricingInputs PackageInputs(IReadOnlyDictionary<Guid, OptionPricingInputs> legInputs)
    {
        if (IsSingleOption)
        {
            return legInputs.TryGetValue(FirstOption.OptionId, out var single) ? single : new OptionPricingInputs(double.NaN, 0m, ScreenMarket.None);
        }

        if (Legs.Any(leg => !legInputs.TryGetValue(leg.Option.OptionId, out var inputs) || !inputs.IsQuotable))
        {
            return new OptionPricingInputs(double.NaN, 0m, ScreenMarket.None);
        }

        var theoreticalValue = Legs.Sum(leg => leg.Sign * leg.Ratio * legInputs[leg.Option.OptionId].TheoreticalValue);
        var tickSize = Legs.Min(leg => legInputs[leg.Option.OptionId].TickSize);
        var coveredWhenClientBuys = Legs.Min(leg => CoveredPackages(leg, legInputs[leg.Option.OptionId].Screen, clientBuysThePackage: true));
        var coveredWhenClientSells = Legs.Min(leg => CoveredPackages(leg, legInputs[leg.Option.OptionId].Screen, clientBuysThePackage: false));
        return new OptionPricingInputs(theoreticalValue, tickSize, new ScreenMarket(null, coveredWhenClientSells, null, coveredWhenClientBuys));
    }

    public IReadOnlyList<LegFill> Allocate(Guid tradeId, ClientSide packageSide, decimal packageQuantity, decimal packagePrice, IReadOnlyDictionary<Guid, OptionPricingInputs> legInputs)
    {
        if (IsSingleOption)
        {
            return [new LegFill(tradeId, FirstOption, packageSide, packageQuantity, packagePrice)];
        }

        if (!CanBeFilledAt(packagePrice))
        {
            throw new ArgumentException($"No leg prices at or above zero add up to a package price of {packagePrice}.", nameof(packagePrice));
        }

        var legPrices = Legs.Select(leg => Math.Max(0m, decimal.Round((decimal)legInputs[leg.Option.OptionId].TheoreticalValue, 8))).ToArray();
        var unexplained = packagePrice - SignedSum(legPrices);
        if (unexplained != 0)
        {
            ExplainOnTheLegs(legPrices, unexplained, packagePrice);
        }

        return
        [
            .. Legs.Select((leg, index) => new LegFill(
                LegTradeIdOf(tradeId, index),
                leg.Option,
                packageSide == ClientSide.Buy ? leg.Direction : Opposite(leg.Direction),
                packageQuantity * leg.Ratio,
                legPrices[index])),
        ];
    }

    public (decimal Bid, decimal Ask) PackageQuoteOf(IReadOnlyDictionary<Guid, LegQuote> legQuotes) =>
        (
            Legs.Sum(leg => leg.Ratio * (leg.Direction == ClientSide.Buy ? legQuotes[leg.Option.OptionId].Bid : -legQuotes[leg.Option.OptionId].Ask)),
            Legs.Sum(leg => leg.Ratio * (leg.Direction == ClientSide.Buy ? legQuotes[leg.Option.OptionId].Ask : -legQuotes[leg.Option.OptionId].Bid)));

    public IReadOnlyList<LegFill> FillAtLegQuotes(Guid tradeId, ClientSide packageSide, decimal packageQuantity, IReadOnlyDictionary<Guid, LegQuote> legQuotes) =>
    [
        .. Legs.Select((leg, index) =>
        {
            var clientSide = packageSide == ClientSide.Buy ? leg.Direction : Opposite(leg.Direction);
            var quote = legQuotes[leg.Option.OptionId];
            return new LegFill(LegTradeIdOf(tradeId, index), leg.Option, clientSide, packageQuantity * leg.Ratio, clientSide == ClientSide.Buy ? quote.Ask : quote.Bid);
        }),
    ];

    public bool CanBeFilledAt(decimal packagePrice) =>
        IsSingleOption
            ? packagePrice > 0
            : (Legs.Any(leg => leg.Direction == ClientSide.Buy) || packagePrice <= 0) && (Legs.Any(leg => leg.Direction == ClientSide.Sell) || packagePrice >= 0);

    private decimal SignedSum(decimal[] legPrices) => Legs.Select((leg, index) => leg.Sign * leg.Ratio * legPrices[index]).Sum();

    private void ExplainOnTheLegs(decimal[] legPrices, decimal unexplained, decimal packagePrice)
    {
        var rising = Enumerable.Range(0, Legs.Count).Where(index => Legs[index].Sign == Math.Sign(unexplained)).ToArray();
        if (rising.Length > 0)
        {
            AbsorbOn(legPrices, rising.MaxBy(index => Legs[index].Ratio * legPrices[index]), unexplained);
            return;
        }

        var mostValuable = Enumerable.Range(0, Legs.Count).MaxBy(index => Legs[index].Ratio * legPrices[index]);
        if (legPrices[mostValuable] + (unexplained / (Legs[mostValuable].Sign * Legs[mostValuable].Ratio)) >= 0)
        {
            AbsorbOn(legPrices, mostValuable, unexplained);
        }
        else
        {
            LowerInProportion(legPrices, mostValuable, packagePrice);
        }
    }

    private void LowerInProportion(decimal[] legPrices, int mostValuable, decimal packagePrice)
    {
        var share = Math.Abs(packagePrice) / Legs.Select((leg, index) => leg.Ratio * legPrices[index]).Sum();
        for (var index = 0; index < legPrices.Length; index++)
        {
            legPrices[index] = decimal.Round(legPrices[index] * share, 8, MidpointRounding.ToZero);
        }

        AbsorbOn(legPrices, mostValuable, packagePrice - SignedSum(legPrices));
    }

    private void AbsorbOn(decimal[] legPrices, int leg, decimal unexplained) =>
        legPrices[leg] += unexplained / (Legs[leg].Sign * Legs[leg].Ratio);

    public static Guid LegTradeIdOf(Guid tradeId, int legIndex)
    {
        var digest = SHA256.HashData([.. tradeId.ToByteArray(), (byte)legIndex]);
        return new Guid(digest.AsSpan(0, 16));
    }

    private static decimal CoveredPackages(StrategyLeg leg, ScreenMarket screen, bool clientBuysThePackage)
    {
        var clientBuysTheLeg = clientBuysThePackage == (leg.Direction == ClientSide.Buy);
        return (clientBuysTheLeg ? screen.AskAmount : screen.BidAmount) / leg.Ratio;
    }

    private static ClientSide Opposite(ClientSide side) => side == ClientSide.Buy ? ClientSide.Sell : ClientSide.Buy;
}
