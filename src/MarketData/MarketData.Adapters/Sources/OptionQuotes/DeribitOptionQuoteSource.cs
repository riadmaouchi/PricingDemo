using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using MarketData.Entities;
using MarketData.UseCases;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MarketData.Adapters.Sources.OptionQuotes;

public sealed partial class DeribitOptionQuoteSource(
    IHttpClientFactory httpClientFactory,
    VenueSwitches venueSwitches,
    IRelayedUnderlyings relayedUnderlyings,
    IOptions<OptionQuoteSourceOptions> sourceOptions,
    TimeProvider timeProvider,
    ILogger<DeribitOptionQuoteSource> logger) : IOptionQuoteSource
{
    public static readonly Uri BaseAddress = new("https://www.deribit.com/api/v2/");

    public string Venue => DeribitOptionQuotes.Venue;

    public async IAsyncEnumerable<OptionQuoteUpdate> StreamQuotesAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(sourceOptions.Value.PollingInterval, timeProvider);
        do
        {
            foreach (var update in await ReadQuotesAsync(cancellationToken))
            {
                yield return update;
            }
        }
        while (await timer.WaitForNextTickAsync(cancellationToken));
    }

    public async Task<IReadOnlyList<OptionQuoteUpdate>> ReadQuotesAsync(CancellationToken cancellationToken)
    {
        if (!await venueSwitches.IsVenueEnabledAsync(Venue, cancellationToken))
        {
            return [];
        }

        var httpClient = httpClientFactory.CreateClient(Venue);
        httpClient.BaseAddress = BaseAddress;
        var summaries = new List<DeribitOptionSummary>();
        foreach (var settlementCurrency in DeribitOptionQuotes.SettlementCurrencies)
        {
            try
            {
                var response = await httpClient.GetFromJsonAsync(
                    $"public/get_book_summary_by_currency?currency={settlementCurrency}&kind=option", DeribitHttpJsonContext.Default.DeribitSummaryResponse, cancellationToken);
                summaries.AddRange(response?.Result ?? []);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogSettlementCurrencyUnavailable(exception, settlementCurrency);
            }
        }

        return ToUpdates(summaries, relayedUnderlyings.CurrentOptionUnderlyings().ToHashSet(StringComparer.Ordinal), timeProvider.GetUtcNow());
    }

    public static IReadOnlyList<OptionQuoteUpdate> ToUpdates(IEnumerable<DeribitOptionSummary> summaries, IReadOnlySet<string> followedUnderlyings, DateTimeOffset quotedAt) =>
        [.. summaries
            .Select(summary => DeribitOptionQuotes.ToUpdate(
                summary.InstrumentName,
                summary.QuoteCurrency is "USDC" or "USD",
                summary.BidPrice,
                summary.AskPrice,
                summary.MarkPrice,
                summary.MarkImpliedVolatility,
                summary.EstimatedDeliveryPrice,
                quotedAt,
                followedUnderlyings,
                forward: DeribitOptionQuotes.ForwardOf(summary.UnderlyingPrice, summary.UnderlyingIndex, summary.EstimatedDeliveryPrice)))
            .OfType<OptionQuoteUpdate>()];

    [LoggerMessage(Level = LogLevel.Warning, Message = "Deribit option quotes settled in {SettlementCurrency} unavailable")]
    private partial void LogSettlementCurrencyUnavailable(Exception exception, string settlementCurrency);
}

public sealed record DeribitSummaryResponse([property: JsonPropertyName("result")] IReadOnlyList<DeribitOptionSummary>? Result);

public sealed record DeribitOptionSummary(
    [property: JsonPropertyName("instrument_name")] string InstrumentName,
    [property: JsonPropertyName("quote_currency")] string QuoteCurrency,
    [property: JsonPropertyName("bid_price")] decimal? BidPrice,
    [property: JsonPropertyName("ask_price")] decimal? AskPrice,
    [property: JsonPropertyName("mark_price")] decimal? MarkPrice,
    [property: JsonPropertyName("mark_iv")] double? MarkImpliedVolatility,
    [property: JsonPropertyName("estimated_delivery_price")] decimal? EstimatedDeliveryPrice,
    [property: JsonPropertyName("underlying_price")] decimal? UnderlyingPrice = null,
    [property: JsonPropertyName("underlying_index")] string? UnderlyingIndex = null);
