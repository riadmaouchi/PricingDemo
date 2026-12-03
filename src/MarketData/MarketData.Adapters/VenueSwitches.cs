using OpenFeature;

namespace MarketData.Adapters;

public sealed class VenueSwitches
{
    private readonly FeatureClient featureClient = Api.Instance.GetClient("market-data");

    public Task<bool> IsVenueEnabledAsync(string venueName, CancellationToken cancellationToken) =>
        featureClient.GetBooleanValueAsync(MarketDataFeatureFlags.VenueEnabled(venueName), true, cancellationToken: cancellationToken);
}
