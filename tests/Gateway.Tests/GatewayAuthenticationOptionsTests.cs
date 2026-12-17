using Gateway.Authentication;

namespace Gateway.Tests;

public sealed class GatewayAuthenticationOptionsTests
{
    [Fact]
    public void A_gateway_without_settings_signs_in_on_the_local_realm_with_https_metadata_and_every_desk_scope()
    {
        var options = new GatewayAuthenticationOptions();

        (options.Authority, options.ClientId, options.ClientSecret, options.RequireHttpsMetadata)
            .ShouldBe(("http://localhost:8080/realms/pricing", "pricing-gateway", string.Empty, true));
        options.EffectiveScopes.ShouldBe([
            "openid", "profile",
            "instruments.read", "instruments.write", "instruments.import",
            "pricing-parameters.read", "pricing-parameters.write",
            "positions.read",
            "request-history.read", "request-history.read-own",
        ]);
    }

    [Fact]
    public void Scopes_set_for_an_environment_replace_the_defaults()
    {
        var options = new GatewayAuthenticationOptions { Scopes = ["openid", "instruments.read"] };

        options.EffectiveScopes.ShouldBe(["openid", "instruments.read"]);
    }
}
