namespace Quoting.Entities;

public readonly record struct BookLevel(decimal Price, decimal Units);

public sealed record VenueOrderBook(string Venue, decimal TakerFee, IReadOnlyList<BookLevel> Bids, IReadOnlyList<BookLevel> Asks, string QuoteCurrency = VenueOrderBook.Dollar)
{
    public const string Dollar = "USD";

    public const decimal MaximumGapToTheSpot = 0.02m;

    public bool IsInDollars => QuoteCurrency == Dollar;

    public VenueOrderBook InDollarsAt(decimal dollarsPerUnitOfCurrency) =>
        this with { Bids = Converted(Bids, dollarsPerUnitOfCurrency), Asks = Converted(Asks, dollarsPerUnitOfCurrency), QuoteCurrency = Dollar };

    public bool IsNear(decimal spotPrice) =>
        Bids.Count > 0 && Asks.Count > 0
        && Math.Abs(Bids.Max(level => level.Price) - spotPrice) <= spotPrice * MaximumGapToTheSpot
        && Math.Abs(Asks.Min(level => level.Price) - spotPrice) <= spotPrice * MaximumGapToTheSpot;

    private static BookLevel[] Converted(IReadOnlyList<BookLevel> levels, decimal dollarsPerUnitOfCurrency) =>
        [.. levels.Select(level => level with { Price = level.Price * dollarsPerUnitOfCurrency })];
}

public sealed record VenueShare(string Venue, decimal Units, decimal Price, decimal Fees);

public sealed record VenueOrder(string Venue, decimal Units, decimal WorstPrice, decimal TakerFee);

public sealed record HedgeRoute(HedgeSide Side, IReadOnlyList<VenueShare> Shares, decimal UnitsWithoutDepth, IReadOnlyList<VenueOrder> Orders)
{
    public decimal Units => Shares.Sum(share => share.Units);

    public decimal Fees => Shares.Sum(share => share.Fees);

    public decimal? AveragePrice => Units > 0m ? Shares.Sum(share => share.Units * share.Price) / Units : null;

    public decimal CostAgainst(decimal referencePrice) =>
        Fees + Shares.Sum(share => share.Units * (Side == HedgeSide.Buy ? share.Price - referencePrice : referencePrice - share.Price));

    public static HedgeRoute CheapestFor(HedgeSide side, decimal units, IEnumerable<VenueOrderBook> books, decimal? limitPrice = null)
    {
        var levels = books
            .SelectMany(book => (side == HedgeSide.Buy ? book.Asks : book.Bids)
                .Where(level => level is { Price: > 0m, Units: > 0m } && IsWithin(limitPrice, side, level.Price))
                .Select(level => (book.Venue, book.TakerFee, Level: level, PriceWithFee: level.Price * (side == HedgeSide.Buy ? 1m + book.TakerFee : 1m - book.TakerFee))));
        var cheapestFirst = side == HedgeSide.Buy
            ? levels.OrderBy(entry => entry.PriceWithFee)
            : levels.OrderByDescending(entry => entry.PriceWithFee);
        var left = Math.Max(units, 0m);
        var taken = new List<(string Venue, decimal TakerFee, decimal Price, decimal Units)>();
        foreach (var entry in cheapestFirst)
        {
            if (left == 0m)
            {
                break;
            }

            var filled = Math.Min(left, entry.Level.Units);
            taken.Add((entry.Venue, entry.TakerFee, entry.Level.Price, filled));
            left -= filled;
        }

        var fillsByVenue = taken.GroupBy(fill => (fill.Venue, fill.TakerFee)).ToArray();
        return new HedgeRoute(
            side,
            [.. fillsByVenue.Select(ShareOf)],
            left,
            [.. fillsByVenue.Select(fills => new VenueOrder(fills.Key.Venue, fills.Sum(fill => fill.Units), fills.Last().Price, fills.Key.TakerFee))]);
    }

    public static VenueShare? CheapestVenueFor(HedgeSide side, decimal units, IEnumerable<VenueOrderBook> books, decimal? limitPrice = null) =>
        books
            .Select(book => CheapestFor(side, units, [book], limitPrice))
            .Where(route => route is { UnitsWithoutDepth: 0m, Shares.Count: 1 })
            .MinBy(route => route.CostAgainst(0m))
            ?.Shares[0];

    private static bool IsWithin(decimal? limitPrice, HedgeSide side, decimal price) =>
        limitPrice is not { } limit || (side == HedgeSide.Buy ? price <= limit : price >= limit);

    private static VenueShare ShareOf(IGrouping<(string Venue, decimal TakerFee), (string Venue, decimal TakerFee, decimal Price, decimal Units)> fills)
    {
        var units = fills.Sum(fill => fill.Units);
        var amount = fills.Sum(fill => fill.Units * fill.Price);
        return new VenueShare(fills.Key.Venue, units, amount / units, amount * fills.Key.TakerFee);
    }
}

public sealed record HedgeCost(decimal? AtOnce, decimal? OverTime)
{
    public static HedgeCost Of(HedgeSide side, decimal units, int slices, IReadOnlyList<VenueOrderBook> books, decimal spotPrice) =>
        new(CostOf(side, units, books, spotPrice), CostOf(side, units / Math.Max(slices, 1), books, spotPrice) * Math.Max(slices, 1));

    private static decimal? CostOf(HedgeSide side, decimal units, IReadOnlyList<VenueOrderBook> books, decimal spotPrice) =>
        HedgeRoute.CheapestFor(side, units, books) is { Units: > 0m, UnitsWithoutDepth: 0m } route ? route.CostAgainst(spotPrice) : null;
}
