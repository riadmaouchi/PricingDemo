using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using Instruments.Entities;
using Instruments.UseCases;
using Microsoft.Extensions.Options;
using OpenFeature;

namespace Instruments.Adapters.Catalogs;

public sealed class BinanceOptionChainCatalog(HttpClient httpClient, IOptions<OptionCatalogUnderlyings> underlyings, IFeatureClient featureClient) : IOptionChainCatalog
{
    public static readonly Uri BaseAddress = new("https://eapi.binance.com/");
    private const string DollarQuoteAsset = "USDT";
    private const string PriceFilterType = "PRICE_FILTER";

    public string VenueName => "binance";

    public async IAsyncEnumerable<ListOptionChainCommand> ListAvailableChainsAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        if (!await featureClient.GetBooleanValueAsync(CatalogFeatureFlags.VenueCatalogEnabled(VenueName), true, cancellationToken: cancellationToken))
        {
            yield break;
        }

        var response = await httpClient.GetFromJsonAsync<BinanceExchangeInformation>("eapi/v1/exchangeInfo", cancellationToken);
        var followedUnderlyings = underlyings.Value.EffectiveSymbols.ToDictionary(symbol => symbol + DollarQuoteAsset, symbol => symbol, StringComparer.Ordinal);
        var listings = (response?.OptionSymbols ?? [])
            .Where(option => followedUnderlyings.ContainsKey(option.Underlying))
            .Select(option => new VenueOptionListing(
                followedUnderlyings[option.Underlying],
                VenueOptionListing.ExpiryDateFromUnixMilliseconds(option.ExpiryDate),
                ParseDecimal(option.StrikePrice),
                option.Side == "CALL" ? OptionRight.Call : OptionRight.Put,
                new VenueListing(
                    VenueName,
                    option.Symbol,
                    option.QuoteAsset,
                    option.Unit,
                    ParseDecimal(option.MinimumQuantity),
                    TickSizeSchedule.Uniform(ParseDecimal(option.Filters.First(filter => filter.FilterType == PriceFilterType).TickSize!)))));
        foreach (var chain in VenueOptionListing.GroupIntoChains(listings))
        {
            yield return chain;
        }
    }

    private static decimal ParseDecimal(string value) => decimal.Parse(value, NumberStyles.Float, CultureInfo.InvariantCulture);

    private sealed record BinanceExchangeInformation([property: JsonPropertyName("optionSymbols")] IReadOnlyList<BinanceOptionSymbol> OptionSymbols);

    private sealed record BinanceOptionSymbol(
        [property: JsonPropertyName("symbol")] string Symbol,
        [property: JsonPropertyName("side")] string Side,
        [property: JsonPropertyName("underlying")] string Underlying,
        [property: JsonPropertyName("quoteAsset")] string QuoteAsset,
        [property: JsonPropertyName("strikePrice")] string StrikePrice,
        [property: JsonPropertyName("expiryDate")] long ExpiryDate,
        [property: JsonPropertyName("unit")] decimal Unit,
        [property: JsonPropertyName("minQty")] string MinimumQuantity,
        [property: JsonPropertyName("filters")] IReadOnlyList<BinanceFilter> Filters);

    private sealed record BinanceFilter(
        [property: JsonPropertyName("filterType")] string FilterType,
        [property: JsonPropertyName("tickSize")] string? TickSize);
}
