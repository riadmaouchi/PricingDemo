using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using OpenFeature;
using OpenFeature.Providers.Memory;

namespace FeatureFlags;

public static class FeatureFlagsHostBuilderExtensions
{
    public const string FlagdConnectionName = "flagd";

    public static IHostApplicationBuilder AddPlatformFeatureFlags(this IHostApplicationBuilder builder)
    {
        var flagdAddress = builder.Configuration.GetConnectionString(FlagdConnectionName);
        builder.Services.AddOpenFeature(featureFlags =>
        {
            if (string.IsNullOrWhiteSpace(flagdAddress))
            {
                featureFlags.AddProvider(_ => new InMemoryProvider());
            }
            else
            {
                featureFlags.AddProvider(_ => FlagdProviderFactory.Create(new Uri(flagdAddress)));
            }
        });
        return builder;
    }
}
