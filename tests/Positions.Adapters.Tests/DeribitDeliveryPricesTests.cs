using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;
using Positions.Adapters.Settlement;

namespace Positions.Adapters.Tests;

public sealed class DeribitDeliveryPricesTests
{
    private static readonly DateOnly Christmas = new(2026, 12, 25);

    private sealed class VenueForTests(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public List<Uri> Asked { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Asked.Add(request.RequestUri!);
            return Task.FromResult(answer(request));
        }
    }

    private static HttpResponseMessage Json(string body) => new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private static DeribitDeliveryPrices PricesFrom(VenueForTests venue) => new(new HttpClient(venue) { BaseAddress = DeribitDeliveryPrices.BaseAddress });

    [Fact]
    public async Task The_delivery_price_of_the_expiry_is_read_from_the_index_of_the_underlying()
    {
        var venue = new VenueForTests(_ => Json("""{"result":{"data":[{"date":"2026-12-26","delivery_price":64000.5},{"date":"2026-12-25","delivery_price":63512.25}],"records_total":2}}"""));

        var price = await PricesFrom(venue).FindAsync("BTC", Christmas, TestContext.Current.CancellationToken);

        price.ShouldBe(63_512.25m);
        venue.Asked.ShouldHaveSingleItem().PathAndQuery.ShouldBe("/api/v2/public/get_delivery_prices?index_name=btc_usd&count=100&offset=0");
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(99, 1)]
    [InlineData(100, 2)]
    [InlineData(250, 3)]
    public async Task An_expiry_settled_long_after_still_finds_its_delivery_price(int daysAgo, int pagesRead)
    {
        var venue = DailyDeliveriesUntil(Christmas, count: 300);

        var price = await PricesFrom(venue).FindAsync("BTC", Christmas.AddDays(-daysAgo), TestContext.Current.CancellationToken);

        price.ShouldBe(60_000m - daysAgo);
        venue.Asked.Count.ShouldBe(pagesRead);
    }

    [Theory]
    [InlineData(-1, 1)]
    [InlineData(300, 4)]
    public async Task An_expiry_without_a_delivery_is_looked_for_no_further_than_needed(int daysAgo, int pagesRead)
    {
        var venue = DailyDeliveriesUntil(Christmas, count: 300);

        (await PricesFrom(venue).FindAsync("BTC", Christmas.AddDays(-daysAgo), TestContext.Current.CancellationToken)).ShouldBeNull();

        venue.Asked.Count.ShouldBe(pagesRead);
    }

    private static VenueForTests DailyDeliveriesUntil(DateOnly latest, int count) => new(request =>
    {
        var asked = QueryHelpers.ParseQuery(request.RequestUri!.Query);
        var offset = int.Parse(asked["offset"]!, CultureInfo.InvariantCulture);
        var page = Enumerable.Range(offset, int.Parse(asked["count"]!, CultureInfo.InvariantCulture)).Where(daysAgo => daysAgo < count);
        return Json(JsonSerializer.Serialize(new { result = new { data = page.Select(daysAgo => new { date = latest.AddDays(-daysAgo).ToString("O", CultureInfo.InvariantCulture), delivery_price = 60_000 - daysAgo }) } }));
    });

    [Fact]
    public async Task A_missing_delivery_an_unexpected_answer_or_an_unreachable_venue_is_no_price()
    {
        (await PricesFrom(new VenueForTests(_ => Json("""{"result":{"data":[{"date":"2026-12-24","delivery_price":1}]}}"""))).FindAsync("BTC", Christmas, TestContext.Current.CancellationToken)).ShouldBeNull();
        (await PricesFrom(new VenueForTests(_ => Json("""{"error":{"code":10001}}"""))).FindAsync("BTC", Christmas, TestContext.Current.CancellationToken)).ShouldBeNull();
        (await PricesFrom(new VenueForTests(_ => Json("""{"result":{"data":{}}}"""))).FindAsync("BTC", Christmas, TestContext.Current.CancellationToken)).ShouldBeNull();
        (await PricesFrom(new VenueForTests(_ => Json("not json"))).FindAsync("BTC", Christmas, TestContext.Current.CancellationToken)).ShouldBeNull();
        (await PricesFrom(new VenueForTests(_ => new HttpResponseMessage(HttpStatusCode.BadGateway))).FindAsync("BTC", Christmas, TestContext.Current.CancellationToken)).ShouldBeNull();
        (await PricesFrom(new VenueForTests(_ => throw new HttpRequestException("unreachable"))).FindAsync("ETH", Christmas, TestContext.Current.CancellationToken)).ShouldBeNull();
    }
}
