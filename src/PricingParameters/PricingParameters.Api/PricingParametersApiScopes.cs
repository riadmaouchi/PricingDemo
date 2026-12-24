using HttpApiConventions;

namespace PricingParameters.Api;

public static class PricingParametersApiScopes
{
    public static readonly ApiScope Read = new("pricing-parameters.read", "Read the pricing parameters of underlyings.") { IsOpenToClients = true };
    public static readonly ApiScope Write = new("pricing-parameters.write", "Define and revise the pricing parameters of underlyings.");

    public static readonly IReadOnlyList<ApiScope> All = [Read, Write];
}
