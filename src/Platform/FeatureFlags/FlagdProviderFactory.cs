using OpenFeature;
using OpenFeature.Providers.Flagd;

namespace FeatureFlags;

public static class FlagdProviderFactory
{
    public static FeatureProvider Create(Uri flagdAddress) =>
        new FlagdProvider(new FlagdConfigBuilder()
            .WithHost(flagdAddress.Host)
            .WithPort(flagdAddress.Port)
            .WithTls(flagdAddress.Scheme == Uri.UriSchemeHttps)
            .Build());
}
