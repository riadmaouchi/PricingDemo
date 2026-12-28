namespace Quoting.Entities;

public sealed record VenueActivity(string Venue, decimal MakerFee, decimal VolumeBefore, IReadOnlyList<VenueTrade> Trades);

public sealed record RestingFills(IReadOnlyList<VenueShare> Shares, decimal Shown)
{
    public decimal Units => Shares.Sum(share => share.Units);
}

public static class RestingSplit
{
    private const int UnitDecimals = 8;

    public static RestingFills Fill(RestingSlice whole, IEnumerable<VenueActivity> venues)
    {
        VenueActivity[] active = [.. venues.Where(venue => venue.VolumeBefore > 0m).OrderByDescending(venue => venue.VolumeBefore).ThenBy(venue => venue.Venue, StringComparer.Ordinal)];
        if (active.Length == 0 || whole.IsDone)
        {
            return new RestingFills([], whole.Shown);
        }

        var units = SplitByVolume(whole.Units - whole.Filled, active);
        var shownSizes = SplitByVolume(whole.ShownSize, active);
        var shown = SplitByVolume(whole.Shown, active);
        var shares = new List<VenueShare>();
        var shownAfter = 0m;
        for (var index = 0; index < active.Length; index++)
        {
            var part = RestingSlice.Restored(whole.Side, units[index], whole.LimitPrice, SomethingShown(shownSizes[index], units[index]), 0m, SomethingShown(shown[index], units[index]));
            foreach (var trade in active[index].Trades)
            {
                part.MatchAgainst(trade);
            }

            shownAfter += part.Shown;
            if (part.Filled > 0m)
            {
                shares.Add(new VenueShare(active[index].Venue, part.Filled, whole.LimitPrice, part.Filled * whole.LimitPrice * active[index].MakerFee));
            }
        }

        return new RestingFills(shares, shownAfter);
    }

    private static decimal SomethingShown(decimal shown, decimal units) => shown > 0m ? Math.Min(shown, units) : units;

    private static decimal[] SplitByVolume(decimal quantity, VenueActivity[] venues)
    {
        var volume = venues.Sum(venue => venue.VolumeBefore);
        decimal[] parts = [.. venues.Select(venue => decimal.Round(quantity * venue.VolumeBefore / volume, UnitDecimals, MidpointRounding.ToZero))];
        parts[0] += quantity - parts.Sum();
        return parts;
    }
}
