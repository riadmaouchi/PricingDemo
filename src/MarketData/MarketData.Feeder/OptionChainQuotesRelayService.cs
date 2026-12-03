using MarketData.UseCases;
using Microsoft.Extensions.Options;

namespace MarketData.Feeder;

public sealed class OptionChainQuotesRelayService(RelayOptionChainQuotes relay, IOptions<OptionChainQuotesRelayOptions> options) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken) => relay.ExecuteAsync(options.Value.PublicationInterval, stoppingToken);
}
