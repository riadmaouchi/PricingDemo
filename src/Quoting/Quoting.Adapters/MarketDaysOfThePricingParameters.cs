using System.Globalization;
using Grpc.Core;
using Microsoft.Extensions.Logging;
using PricingParameters.Contracts.Grpc;
using Quoting.Entities;
using Quoting.UseCases;

namespace Quoting.Adapters;

public sealed partial class MarketDaysOfThePricingParameters(
    UnderlyingPricingParametersService.UnderlyingPricingParametersServiceClient? parameters,
    TimeProvider timeProvider,
    ILogger<MarketDaysOfThePricingParameters> logger) : IMarketDayHistory
{
    public static readonly TimeSpan CallDeadline = TimeSpan.FromSeconds(20);

    public async Task<IReadOnlyList<MarketDay>> FinishedDaysOfAsync(string underlyingSymbol)
    {
        if (parameters is null)
        {
            return [];
        }

        try
        {
            var response = await parameters.ListDailyMarketsAsync(
                new ListDailyMarketsRequest { UnderlyingSymbol = underlyingSymbol },
                deadline: timeProvider.GetUtcNow().UtcDateTime.Add(CallDeadline));
            return [.. response.Days.Select(day => new MarketDay(DateOnly.ParseExact(day.Day, "yyyy-MM-dd", CultureInfo.InvariantCulture), day.Price, day.ImpliedVolatility * 100))];
        }
        catch (RpcException unanswered)
        {
            LogUnanswered(underlyingSymbol, unanswered.StatusCode);
            return [];
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The daily markets of {Underlying} could not be read ({Status}); its value at risk is not measured")]
    private partial void LogUnanswered(string underlying, StatusCode status);
}
