using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using Instruments.Entities;
using Instruments.UseCases;
using Microsoft.Extensions.Options;
using OpenFeature;

namespace Instruments.Adapters.Catalogs;

public sealed class OkxOptionChainCatalog(HttpClient httpClient, IOptions<OptionCatalogUnderlyings> underlyings, IFeatureClient featureClient) : IOptionChainCatalog
{
    public static readonly Uri BaseAddress = new("https://www.okx.com/");
    private static readonly HashSet<string> OkxListedOptionFamilies = new(["BTC", "ETH"], StringComparer.Ordinal);

    public string VenueName => "okx";

    public async IAsyncEnumerable<ListOptionChainCommand> ListAvailableChainsAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        if (!await featureClient.GetBooleanValueAsync(CatalogFeatureFlags.VenueCatalogEnabled(VenueName), true, cancellationToken: cancellationToken))
        {
            yield break;
        }

        foreach (var underlyingSymbol in underlyings.Value.EffectiveSymbols.Where(OkxListedOptionFamilies.Contains))
        {
            var response = await httpClient.GetFromJsonAsync<OkxInstrumentsResponse>(
                $"api/v5/public/instruments?instType=OPTION&instFamily={underlyingSymbol}-USD",
                cancellationToken);
            var listings = (response?.Data ?? [])
                .Where(instrument => instrument.State == "live")
                .Select(instrument => new VenueOptionListing(
                    underlyingSymbol,
                    VenueOptionListing.ExpiryDateFromUnixMilliseconds(long.Parse(instrument.ExpiryTime, CultureInfo.InvariantCulture)),
                    ParseDecimal(instrument.Strike),
                    instrument.OptionType == "C" ? OptionRight.Call : OptionRight.Put,
                    new VenueListing(
                        VenueName,
                        instrument.InstrumentId,
                        instrument.SettlementCurrency,
                        ParseDecimal(instrument.ContractMultiplier),
                        ParseDecimal(instrument.MinimumSize),
                        TickSizeSchedule.Uniform(ParseDecimal(instrument.TickSize)))));
            foreach (var chain in VenueOptionListing.GroupIntoChains(listings))
            {
                yield return chain;
            }
        }
    }

    private static decimal ParseDecimal(string value) => decimal.Parse(value, NumberStyles.Float, CultureInfo.InvariantCulture);

    private sealed record OkxInstrumentsResponse([property: JsonPropertyName("data")] IReadOnlyList<OkxInstrument> Data);

    private sealed record OkxInstrument(
        [property: JsonPropertyName("instId")] string InstrumentId,
        [property: JsonPropertyName("stk")] string Strike,
        [property: JsonPropertyName("optType")] string OptionType,
        [property: JsonPropertyName("expTime")] string ExpiryTime,
        [property: JsonPropertyName("tickSz")] string TickSize,
        [property: JsonPropertyName("ctMult")] string ContractMultiplier,
        [property: JsonPropertyName("minSz")] string MinimumSize,
        [property: JsonPropertyName("settleCcy")] string SettlementCurrency,
        [property: JsonPropertyName("state")] string State);
}
