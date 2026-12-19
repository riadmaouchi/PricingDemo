using System.Net;
using System.Text;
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
        venue.Asked.ShouldHaveSingleItem().PathAndQuery.ShouldBe("/api/v2/public/get_delivery_prices?index_name=btc_usd&count=30");
    }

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
