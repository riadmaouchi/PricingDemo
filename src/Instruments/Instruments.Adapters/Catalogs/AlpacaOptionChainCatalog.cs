using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using Instruments.Contracts.Products;
using Instruments.Entities;
using Instruments.UseCases;
using Microsoft.Extensions.Options;
using OpenFeature;

namespace Instruments.Adapters.Catalogs;

public sealed class AlpacaCatalogOptions
{
    public const string SectionName = "Catalogs:Alpaca";

    public string? ApiKeyId { get; set; }

    public string? ApiSecretKey { get; set; }

    public Uri BaseAddress { get; set; } = new("https://paper-api.alpaca.markets/");

    public int WeeklyExpiries { get; set; } = 6;

    public bool HasKey => !string.IsNullOrWhiteSpace(ApiKeyId) && !string.IsNullOrWhiteSpace(ApiSecretKey);
}

public sealed class AlpacaOptionChainCatalog(HttpClient httpClient, IOptions<AlpacaCatalogOptions> options, IFeatureClient featureClient, TimeProvider timeProvider) : IOptionChainCatalog
{
    private const string IndexSymbol = "SPX";
    private const string RootSettledAtTheClose = "SPXW";
    private const decimal OneContract = 1m;
    private static readonly TickSizeSchedule Ticks = new(0.05m, [new TickSizeStep(3m, 0.10m)]);

    public string VenueName => "alpaca";

    public async IAsyncEnumerable<ListOptionChainCommand> ListAvailableChainsAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        if (!await featureClient.GetBooleanValueAsync(CatalogFeatureFlags.VenueCatalogEnabled(VenueName), true, cancellationToken: cancellationToken))
        {
            yield break;
        }

        var product = OptionProducts.Of(IndexSymbol);
        foreach (var expiry in product.WeeklyExpiriesAfter(DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime), options.Value.WeeklyExpiries))
        {
            var contracts = await ContractsOfAsync(expiry, cancellationToken);
            foreach (var chain in VenueOptionListing.GroupIntoChains(contracts.Where(contract => contract.IsTradable).Select(ToVenueOptionListing).Where(listing => product.Follows(listing.Strike))))
            {
                yield return chain;
            }
        }
    }

    private async Task<IReadOnlyList<AlpacaContract>> ContractsOfAsync(DateOnly expiry, CancellationToken cancellationToken)
    {
        var contracts = new List<AlpacaContract>();
        string? pageToken = null;
        do
        {
            var nextPage = string.IsNullOrEmpty(pageToken) ? string.Empty : $"&page_token={Uri.EscapeDataString(pageToken)}";
            var address = string.Create(CultureInfo.InvariantCulture, $"v2/options/contracts?underlying_symbols={IndexSymbol}&root_symbol={RootSettledAtTheClose}&expiration_date={expiry:yyyy-MM-dd}&limit=1000{nextPage}");
            var page = await httpClient.GetFromJsonAsync<AlpacaContractsPage>(address, cancellationToken);
            contracts.AddRange(page?.Contracts ?? []);
            pageToken = page?.NextPageToken;
        }
        while (!string.IsNullOrEmpty(pageToken));

        return contracts;
    }

    private VenueOptionListing ToVenueOptionListing(AlpacaContract contract) =>
        new(
            IndexSymbol,
            contract.ExpirationDate,
            decimal.Parse(contract.StrikePrice, NumberStyles.Float, CultureInfo.InvariantCulture),
            contract.Type == "call" ? OptionRight.Call : OptionRight.Put,
            new VenueListing(VenueName, contract.Symbol, "USD", decimal.Parse(contract.Multiplier, NumberStyles.Float, CultureInfo.InvariantCulture), OneContract, Ticks));

    private sealed record AlpacaContractsPage(
        [property: JsonPropertyName("option_contracts")] IReadOnlyList<AlpacaContract>? Contracts,
        [property: JsonPropertyName("next_page_token")] string? NextPageToken);

    private sealed record AlpacaContract(
        [property: JsonPropertyName("symbol")] string Symbol,
        [property: JsonPropertyName("tradable")] bool IsTradable,
        [property: JsonPropertyName("expiration_date")] DateOnly ExpirationDate,
        [property: JsonPropertyName("type")] string Type,
        [property: JsonPropertyName("strike_price")] string StrikePrice,
        [property: JsonPropertyName("multiplier")] string Multiplier);
}
