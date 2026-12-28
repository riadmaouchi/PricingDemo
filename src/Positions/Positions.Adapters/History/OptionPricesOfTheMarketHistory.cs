using System.Collections.ObjectModel;
using System.Globalization;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using InternalServices;
using MarketHistory.Contracts.Grpc;
using Microsoft.Extensions.Logging;
using Positions.Entities;
using Positions.UseCases;

namespace Positions.Adapters.History;

public sealed partial class OptionPricesOfTheMarketHistory(
    MarketHistoryService.MarketHistoryServiceClient? history,
    InternalServiceAddresses addresses,
    TimeProvider timeProvider,
    ILogger<OptionPricesOfTheMarketHistory> logger) : IRecordedOptionPrices
{
    public async Task<IReadOnlyDictionary<OptionTerms, decimal>> PricesAtAsync(OptionChainOfTheDesk chain, DateTimeOffset at, CancellationToken cancellationToken)
    {
        if (history is null)
        {
            return ReadOnlyDictionary<OptionTerms, decimal>.Empty;
        }

        try
        {
            var answer = await history.ListOptionMidsAsync(
                new ListOptionMidsRequest
                {
                    UnderlyingSymbol = chain.UnderlyingSymbol,
                    ExpiryDate = chain.ExpiryDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    At = Timestamp.FromDateTimeOffset(at),
                },
                deadline: timeProvider.GetUtcNow().UtcDateTime + addresses.CallDeadline,
                cancellationToken: cancellationToken);
            return answer.Mids.ToDictionary(mid => new OptionTerms(mid.Strike.ToDecimal(), System.Enum.Parse<OptionRight>(mid.Right)), mid => mid.Price.ToDecimal());
        }
        catch (RpcException exception) when (!cancellationToken.IsCancellationRequested)
        {
            LogPricesNotRead(logger, chain.UnderlyingSymbol, chain.ExpiryDate, at, exception);
            return ReadOnlyDictionary<OptionTerms, decimal>.Empty;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The recorded prices of {UnderlyingSymbol} {ExpiryDate} at {At} could not be read: its options are not measured")]
    private static partial void LogPricesNotRead(ILogger logger, string underlyingSymbol, DateOnly expiryDate, DateTimeOffset at, Exception exception);
}
