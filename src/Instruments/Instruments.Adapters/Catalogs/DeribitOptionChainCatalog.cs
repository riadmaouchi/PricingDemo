using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using Instruments.Entities;
using Instruments.UseCases;
using Microsoft.Extensions.Options;
using OpenFeature;

namespace Instruments.Adapters.Catalogs;

public sealed class DeribitOptionChainCatalog(HttpClient httpClient, IOptions<OptionCatalogUnderlyings> underlyings, IFeatureClient featureClient) : IOptionChainCatalog
{
    public static readonly Uri BaseAddress = new("https://www.deribit.com/api/v2/");
    private static readonly string[] SettlementCurrencies = ["BTC", "ETH", "USDC"];

    public string VenueName => "deribit";

    public async IAsyncEnumerable<ListOptionChainCommand> ListAvailableChainsAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        if (!await featureClient.GetBooleanValueAsync(CatalogFeatureFlags.VenueCatalogEnabled(VenueName), true, cancellationToken: cancellationToken))
        {
            yield break;
        }

        var followedUnderlyings = underlyings.Value.EffectiveSymbols.ToHashSet(StringComparer.Ordinal);
        foreach (var settlementCurrency in SettlementCurrencies)
        {
            var response = await httpClient.GetFromJsonAsync<DeribitInstrumentsResponse>(
                $"public/get_instruments?currency={settlementCurrency}&kind=option&expired=false",
                cancellationToken);
            var listings = (response?.Result ?? [])
                .Where(instrument => followedUnderlyings.Contains(instrument.BaseCurrency))
                .Select(ToVenueOptionListing);
            foreach (var chain in VenueOptionListing.GroupIntoChains(listings))
            {
                yield return chain;
            }
        }
    }

    private VenueOptionListing ToVenueOptionListing(DeribitInstrument instrument) =>
        new(
            instrument.BaseCurrency,
            VenueOptionListing.ExpiryDateFromUnixMilliseconds(instrument.ExpirationTimestamp),
            instrument.Strike,
            instrument.OptionType == "call" ? OptionRight.Call : OptionRight.Put,
            new VenueListing(
                VenueName,
                instrument.InstrumentName,
                instrument.QuoteCurrency,
                instrument.ContractSize,
                instrument.MinimumTradeAmount,
                new TickSizeSchedule(
                    instrument.TickSize,
                    [.. (instrument.TickSizeSteps ?? []).Select(step => new TickSizeStep(step.AbovePrice, step.TickSize))])));

    private sealed record DeribitInstrumentsResponse([property: JsonPropertyName("result")] IReadOnlyList<DeribitInstrument> Result);

    private sealed record DeribitInstrument(
        [property: JsonPropertyName("instrument_name")] string InstrumentName,
        [property: JsonPropertyName("base_currency")] string BaseCurrency,
        [property: JsonPropertyName("quote_currency")] string QuoteCurrency,
        [property: JsonPropertyName("option_type")] string OptionType,
        [property: JsonPropertyName("strike")] decimal Strike,
        [property: JsonPropertyName("expiration_timestamp")] long ExpirationTimestamp,
        [property: JsonPropertyName("tick_size")] decimal TickSize,
        [property: JsonPropertyName("tick_size_steps")] IReadOnlyList<DeribitTickSizeStep>? TickSizeSteps,
        [property: JsonPropertyName("contract_size")] decimal ContractSize,
        [property: JsonPropertyName("min_trade_amount")] decimal MinimumTradeAmount);

    private sealed record DeribitTickSizeStep(
        [property: JsonPropertyName("above_price")] decimal AbovePrice,
        [property: JsonPropertyName("tick_size")] decimal TickSize);
}
