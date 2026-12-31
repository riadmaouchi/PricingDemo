namespace Quoting.Entities;

public enum ChildOrderState
{
    Sent,
    Unanswered,
    Filled,
    PartiallyFilled,
    Rejected,
}

public sealed record ChildOrderReport(decimal Filled, decimal Price, string? Rejection = null);

public sealed record ChildOrder(Guid ChildId, string Venue, decimal Units, decimal LimitPrice, decimal TakerFee, DateTimeOffset SentAt)
{
    public ChildOrderState State { get; init; } = ChildOrderState.Sent;

    public decimal Filled { get; init; }

    public decimal Price { get; init; }

    public string? Rejection { get; init; }

    public bool IsOpen => State is ChildOrderState.Sent or ChildOrderState.Unanswered;

    public decimal UnitsHeld => IsOpen ? Units : Filled;

    public decimal Fees => Filled * Price * TakerFee;

    public ChildOrder After(ChildOrderReport? report)
    {
        if (!IsOpen)
        {
            return this;
        }

        if (report is null || report.Filled < 0m || report.Filled > Units || (report.Filled > 0m && report.Price <= 0m))
        {
            return this with { State = ChildOrderState.Unanswered };
        }

        return this with { State = StateOf(report.Filled), Filled = report.Filled, Price = report.Filled > 0m ? report.Price : 0m, Rejection = report.Rejection };
    }

    private ChildOrderState StateOf(decimal filled)
    {
        if (filled == Units)
        {
            return ChildOrderState.Filled;
        }

        return filled > 0m ? ChildOrderState.PartiallyFilled : ChildOrderState.Rejected;
    }
}

public sealed class RoutedHedge(HedgeSide side, decimal units, decimal? limitPrice, IEnumerable<ChildOrder>? children = null, VenueShare? bestVenue = null)
{
    public const int MaximumRounds = 3;

    private readonly List<ChildOrder> children = [.. children ?? []];

    private int rounds;

    public IReadOnlyList<ChildOrder> Children => children;

    public VenueShare? BestVenue { get; private set; } = bestVenue;

    public decimal? SavedAgainstBestVenue =>
        BestVenue is { } best && AveragePrice is { } price
            ? Filled * (CostPerUnit(best.Price, best.Fees, best.Units) - CostPerUnit(price, Fees, Filled))
            : null;

    public IEnumerable<ChildOrder> OpenChildren => children.Where(child => child.IsOpen);

    public decimal UnitsToRoute => Math.Max(units - children.Sum(child => child.UnitsHeld), 0m);

    public decimal Filled => children.Sum(child => child.Filled);

    public decimal Fees => children.Sum(child => child.Fees);

    public decimal? AveragePrice => Filled > 0m ? children.Sum(child => child.Filled * child.Price) / Filled : null;

    public bool MayRouteAgain => UnitsToRoute > 0m && rounds < MaximumRounds;

    public IReadOnlyList<VenueShare> SumPerVenue() =>
        [.. children
            .Where(child => child.Filled > 0m)
            .GroupBy(child => child.Venue)
            .Select(venue => new VenueShare(venue.Key, venue.Sum(child => child.Filled), venue.Sum(child => child.Filled * child.Price) / venue.Sum(child => child.Filled), venue.Sum(child => child.Fees)))];

    public IReadOnlyList<ChildOrder> Route(IEnumerable<VenueOrderBook> books, DateTimeOffset now)
    {
        if (!MayRouteAgain)
        {
            return [];
        }

        var isFirstRound = rounds == 0;
        rounds++;
        VenueOrderBook[] open = [.. books.Where(book => MayReceive(book.Venue))];
        var route = HedgeRoute.CheapestFor(side, UnitsToRoute, open, limitPrice);
        if (isFirstRound && route.UnitsWithoutDepth > 0m)
        {
            return [];
        }

        if (isFirstRound)
        {
            BestVenue = HedgeRoute.CheapestVenueFor(side, units, open, limitPrice);
        }

        ChildOrder[] sent = [.. route.Orders.Select(order => new ChildOrder(Guid.CreateVersion7(now), order.Venue, order.Units, order.WorstPrice, order.TakerFee, now))];
        children.AddRange(sent);
        return sent;
    }

    public void Record(Guid childId, ChildOrderReport? report)
    {
        var index = children.FindIndex(child => child.ChildId == childId);
        if (index >= 0)
        {
            children[index] = children[index].After(report);
        }
    }

    private decimal CostPerUnit(decimal price, decimal fees, decimal quantity) =>
        (side == HedgeSide.Buy ? price : -price) + (fees / quantity);

    private bool MayReceive(string venue) =>
        !children.Exists(child => child.Venue == venue && child.State is ChildOrderState.Rejected or ChildOrderState.PartiallyFilled or ChildOrderState.Unanswered);
}
