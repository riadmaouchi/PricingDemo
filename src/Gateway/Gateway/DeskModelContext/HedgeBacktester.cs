using System.Net;
using Duende.AccessTokenManagement;
using InternalServices;
using Microsoft.AspNetCore.Mvc;
using ModelContextProtocol;

namespace Gateway.DeskModelContext;

public sealed record ReplayedSetting(string Strategy, decimal ParticipationRate);

public sealed record HedgeToReplay(
    string UnderlyingSymbol,
    string Side,
    decimal Units,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    IReadOnlyList<ReplayedSetting> Settings,
    int SliceSeconds,
    decimal? LimitPrice);

public sealed record RemainingUnits(DateTimeOffset At, decimal Units);

public sealed record ReplayedHedge(
    string? Refusal,
    string? State,
    decimal Filled,
    decimal? AveragePrice,
    decimal? SlippageAgainstArrival,
    decimal? SlippageAgainstTimeWeightedPrice,
    decimal? SlippageAgainstVolumeWeightedPrice,
    bool FollowsVolumeProfile,
    IReadOnlyList<RemainingUnits> Remaining);

public sealed record ReplayedPeriod(
    int MarketSamples,
    decimal? ArrivalPrice,
    decimal? PeriodTimeWeightedPrice,
    decimal? PeriodVolumeWeightedPrice,
    decimal PeriodTradedVolume,
    IReadOnlyList<ReplayedHedge> Hedges);

public sealed class HedgeBacktester(HttpClient service)
{
    public const string Scope = "backtests.run";

    private static readonly Uri Comparisons = new("/v1/hedge-comparisons", UriKind.Relative);
    private static readonly ClientCredentialsClientName Identity = ClientCredentialsClientName.Parse("desk-model-context");

    public static void AddTo(IHostApplicationBuilder builder)
    {
        builder.AddServiceAuthentication(Identity, Scope);
        builder.Services.AddHttpClient<HedgeBacktester>(client => client.BaseAddress = new Uri("https+http://quoting-backtester"))
            .AddClientCredentialsTokenHandler(Identity);
    }

    public async Task<ReplayedPeriod> ReplayAsync(HedgeToReplay hedge, CancellationToken cancellationToken)
    {
        using var response = await service.PostAsJsonAsync(Comparisons, hedge, cancellationToken);
        if (response.StatusCode == HttpStatusCode.BadRequest)
        {
            var refusal = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>(cancellationToken);
            throw new McpException(string.Join(" ", refusal?.Errors.Values.SelectMany(reasons => reasons) ?? []));
        }

        if (!response.IsSuccessStatusCode)
        {
            throw new McpException(response.StatusCode == HttpStatusCode.ServiceUnavailable
                ? "The market history does not answer."
                : $"The backtester answered {(int)response.StatusCode}.");
        }

        return await response.Content.ReadFromJsonAsync<ReplayedPeriod>(cancellationToken)
            ?? throw new McpException("The backtester answered nothing.");
    }
}
