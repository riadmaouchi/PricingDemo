using MarketData.Entities;

namespace MarketData.Tests;

public sealed class ListedOptionQuoteTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 16, 0, 0, TimeSpan.Zero);

    private static readonly ListedOptionQuote Kept = new("BTC-25DEC26-60000-C", 60_000m, QuotedOptionRight.Call, 2_400m, 2_450m, 2_425m, 0.52, 1.5m, 2m, Now);

    private static readonly (string Field, ListedOptionQuote Moved)[] Moves =
    [
        (nameof(ListedOptionQuote.VenueSymbol), Kept with { VenueSymbol = "BTC-25DEC26-61000-C" }),
        (nameof(ListedOptionQuote.Strike), Kept with { Strike = 61_000m }),
        (nameof(ListedOptionQuote.Right), Kept with { Right = QuotedOptionRight.Put }),
        (nameof(ListedOptionQuote.BidPrice), Kept with { BidPrice = 2_405m }),
        (nameof(ListedOptionQuote.AskPrice), Kept with { AskPrice = null }),
        (nameof(ListedOptionQuote.MarkPrice), Kept with { MarkPrice = 2_430m }),
        (nameof(ListedOptionQuote.MarkImpliedVolatility), Kept with { MarkImpliedVolatility = 0.53 }),
        (nameof(ListedOptionQuote.BidAmount), Kept with { BidAmount = 1.6m }),
        (nameof(ListedOptionQuote.AskAmount), Kept with { AskAmount = 2.1m }),
    ];

    public static TheoryData<string, ListedOptionQuote> MovedMarkets()
    {
        var rows = new TheoryData<string, ListedOptionQuote>();
        foreach (var (field, moved) in Moves)
        {
            rows.Add(field, moved);
        }

        return rows;
    }

    [Theory]
    [MemberData(nameof(MovedMarkets))]
    public void A_quote_whose_market_moved_has_another_market(string movedField, ListedOptionQuote moved)
    {
        moved.HasSameMarketAs(Kept).ShouldBeFalse(movedField);
        Kept.HasSameMarketAs(moved).ShouldBeFalse(movedField);
    }

    [Fact]
    public void A_quote_stamped_again_without_moving_has_the_same_market()
    {
        (Kept with { QuotedAt = Now.AddMilliseconds(250) }).HasSameMarketAs(Kept).ShouldBeTrue();
        (Kept with { QuotedAt = null }).HasSameMarketAs(Kept).ShouldBeTrue();
    }

    [Fact]
    public void Every_field_but_the_venue_time_is_part_of_the_market()
    {
        var marketFields = typeof(ListedOptionQuote).GetProperties().Select(property => property.Name).Where(name => name != nameof(ListedOptionQuote.QuotedAt));

        marketFields.ShouldBe(Moves.Select(move => move.Field), ignoreOrder: true);
    }
}
