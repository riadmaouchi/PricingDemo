using ContainerReadiness;
using DotNet.Testcontainers.Builders;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using NATS.Client.Core;
using Testcontainers.Nats;
using Testcontainers.PostgreSql;

namespace Instruments.Api.IntegrationTests;

public sealed class InstrumentsApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly PostgreSqlContainer postgres = new PostgreSqlBuilder("postgres:18").WithWaitStrategy(Wait.ForUnixContainer().AddCustomWaitStrategy(new PostgresAcceptsConnections())).Build();
    private readonly NatsContainer nats = new NatsBuilder("nats:2.15.3").WithCommand("--jetstream").Build();

    public NatsConnection? MessagingConnection { get; private set; }

    public Task FreezeDatabaseAsync() => postgres.PauseAsync();

    public Task ThawDatabaseAsync() => postgres.UnpauseAsync();

    public async ValueTask InitializeAsync()
    {
        await Task.WhenAll(postgres.StartAsync(), nats.StartAsync());
        MessagingConnection = new NatsConnection(new NatsOpts { Url = nats.GetConnectionString() });
        await MessagingConnection.ConnectAsync();
    }

    public new async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        if (MessagingConnection is not null)
        {
            await MessagingConnection.DisposeAsync();
        }

        await Task.WhenAll(postgres.DisposeAsync().AsTask(), nats.DisposeAsync().AsTask());
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:instruments-db", postgres.GetConnectionString());
        builder.UseSetting("ConnectionStrings:messaging", nats.GetConnectionString());
        builder.UseSetting("Messaging:Transport", "Nats");
        builder.UseSetting("Authentication:Authority", TestAccessTokens.Issuer);
        builder.UseSetting("Authentication:Audience", TestAccessTokens.Audience);
        builder.ConfigureTestServices(services =>
            services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
            {
                var configuration = new OpenIdConnectConfiguration { Issuer = TestAccessTokens.Issuer };
                configuration.SigningKeys.Add(TestAccessTokens.SigningKey);
                options.Configuration = configuration;
                options.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(configuration);
                options.TokenValidationParameters.ValidIssuer = TestAccessTokens.Issuer;
                options.TokenValidationParameters.IssuerSigningKey = TestAccessTokens.SigningKey;
            }));
    }
}
