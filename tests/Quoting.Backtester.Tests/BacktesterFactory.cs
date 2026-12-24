using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Quoting.UseCases;

namespace Quoting.Backtester.Tests;

public sealed class BacktesterFactory(IRecordedMarket? recordedMarket = null) : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("Authentication:Authority", TestAccessTokens.Issuer);
        builder.UseSetting("InternalServices:MarketHistoryGrpc", recordedMarket is null ? "" : "https://market-history");
        builder.ConfigureTestServices(services =>
        {
            if (recordedMarket is not null)
            {
                services.AddSingleton(recordedMarket);
            }

            services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
            {
                var configuration = new OpenIdConnectConfiguration { Issuer = TestAccessTokens.Issuer };
                configuration.SigningKeys.Add(TestAccessTokens.SigningKey);
                options.Configuration = configuration;
                options.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(configuration);
                options.TokenValidationParameters.ValidIssuer = TestAccessTokens.Issuer;
                options.TokenValidationParameters.IssuerSigningKey = TestAccessTokens.SigningKey;
            });
        });
    }
}
