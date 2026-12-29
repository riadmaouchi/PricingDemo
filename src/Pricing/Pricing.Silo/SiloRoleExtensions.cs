using System.Reflection;
using Orleans.Configuration;
using Pricing.Grains;

namespace Pricing.Silo;

public static class SiloRoleExtensions
{
    public const string ConfigurationKey = "Silo:Role";

    public static SiloRole SiloRoleOf(this IConfiguration configuration) => configuration.GetValue(ConfigurationKey, SiloRole.PricingAndQuoting);

    public static bool Prices(this SiloRole role) => role is not SiloRole.Quoting;

    public static bool Quotes(this SiloRole role) => role is not SiloRole.Pricing;

    public static ISiloBuilder HostOnlyTheGrainsOf(this ISiloBuilder silo, SiloRole role, Assembly quotingGrains)
    {
        silo.Services.PostConfigure<GrainTypeOptions>(grains => grains.Classes.RemoveWhere(grain =>
            grain.Assembly == typeof(OptionChainGrain).Assembly && !role.Prices() || grain.Assembly == quotingGrains && !role.Quotes()));
        return silo;
    }
}
