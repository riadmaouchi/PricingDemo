using MarketData.UseCases;
using Microsoft.Extensions.Options;

namespace MarketData.Feeder;

public sealed class UnderlyingPriceRelayService(RelayVenueSpotQuotes relay, IOptions<UnderlyingPriceRelayOptions> options) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken) => relay.ExecuteAsync(options.Value.PublicationInterval, stoppingToken);
}
