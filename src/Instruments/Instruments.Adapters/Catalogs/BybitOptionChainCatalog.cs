using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using Instruments.Entities;
using Instruments.UseCases;
using Microsoft.Extensions.Options;
using OpenFeature;

namespace Instruments.Adapters.Catalogs;

public sealed class BybitOptionChainCatalog(HttpClient httpClient, IOptions<OptionCatalogUnderlyings> underlyings, IFeatureClient featureClient) : IOptionChainCatalog
{
    public static readonly Uri BaseAddress = new("https://api.bybit.com/");
    private const int StrikeSegmentIndex = 2;
    private const decimal BybitContractMultiplier = 1m;

    public string VenueName => "bybit";

    public async IAsyncEnumerable<ListOptionChainCommand> ListAvailableChainsAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        if (!await featureClient.GetBooleanValueAsync(CatalogFeatureFlags.VenueCatalogEnabled(VenueName), true, cancellationToken: cancellationToken))
        {
            yield break;
        }

        foreach (var underlyingSymbol in underlyings.Value.EffectiveSymbols)
        {
            var listings = new List<VenueOptionListing>();
            string? pageCursor = null;
            do
            {
                var response = await httpClient.GetFromJsonAsync<BybitInstrumentsResponse>(
                    $"v5/market/instruments-info?category=option&baseCoin={underlyingSymbol}&limit=1000&cursor={Uri.EscapeDataString(pageCursor ?? string.Empty)}",
                    cancellationToken);
                listings.AddRange((response?.Result.List ?? [])
                    .Where(instrument => instrument.Status == "Trading")
                    .Select(instrument => ToVenueOptionListing(underlyingSymbol, instrument)));
                pageCursor = string.IsNullOrEmpty(response?.Result.NextPageCursor) ? null : response.Result.NextPageCursor;
            }
            while (pageCursor is not null);

            foreach (var chain in VenueOptionListing.GroupIntoChains(listings))
            {
                yield return chain;
            }
        }
    }

    private VenueOptionListing ToVenueOptionListing(string underlyingSymbol, BybitInstrument instrument) =>
        new(
            underlyingSymbol,
            VenueOptionListing.ExpiryDateFromUnixMilliseconds(long.Parse(instrument.DeliveryTime, CultureInfo.InvariantCulture)),
            ParseDecimal(instrument.Symbol.Split('-')[StrikeSegmentIndex]),
            instrument.OptionsType == "Call" ? OptionRight.Call : OptionRight.Put,
            new VenueListing(
                VenueName,
                instrument.Symbol,
                instrument.QuoteCoin,
                BybitContractMultiplier,
                ParseDecimal(instrument.LotSizeFilter.MinimumOrderQuantity),
                TickSizeSchedule.Uniform(ParseDecimal(instrument.PriceFilter.TickSize))));

    private static decimal ParseDecimal(string value) => decimal.Parse(value, NumberStyles.Float, CultureInfo.InvariantCulture);

    private sealed record BybitInstrumentsResponse([property: JsonPropertyName("result")] BybitInstrumentsPage Result);

    private sealed record BybitInstrumentsPage(
        [property: JsonPropertyName("list")] IReadOnlyList<BybitInstrument> List,
        [property: JsonPropertyName("nextPageCursor")] string? NextPageCursor);

    private sealed record BybitInstrument(
        [property: JsonPropertyName("symbol")] string Symbol,
        [property: JsonPropertyName("optionsType")] string OptionsType,
        [property: JsonPropertyName("deliveryTime")] string DeliveryTime,
        [property: JsonPropertyName("status")] string Status,
        [property: JsonPropertyName("quoteCoin")] string QuoteCoin,
        [property: JsonPropertyName("priceFilter")] BybitPriceFilter PriceFilter,
        [property: JsonPropertyName("lotSizeFilter")] BybitLotSizeFilter LotSizeFilter);

    private sealed record BybitPriceFilter([property: JsonPropertyName("tickSize")] string TickSize);

    private sealed record BybitLotSizeFilter([property: JsonPropertyName("minOrderQty")] string MinimumOrderQuantity);
}
