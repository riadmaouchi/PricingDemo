using ContainerReadiness;
using DotNet.Testcontainers.Builders;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Npgsql;
using PricingParameters.Adapters.Persistence;
using Respawn;
using Testcontainers.Nats;
using Testcontainers.PostgreSql;

namespace PricingParameters.Api.IntegrationTests;

public sealed class PricingParametersApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly PostgreSqlContainer postgres = new PostgreSqlBuilder("postgres:18").WithWaitStrategy(Wait.ForUnixContainer().AddCustomWaitStrategy(new PostgresAcceptsConnections())).Build();
    private readonly NatsContainer nats = new NatsBuilder("nats:2.15.3").WithCommand("--jetstream").Build();
    private Respawner? respawner;

    public string DatabaseConnectionString => postgres.GetConnectionString();

    public async ValueTask InitializeAsync()
    {
        await Task.WhenAll(postgres.StartAsync(), nats.StartAsync());
        _ = Services;
        await using var connection = new NpgsqlConnection(DatabaseConnectionString);
        await connection.OpenAsync();
        respawner = await Respawner.CreateAsync(connection, new RespawnerOptions
        {
            DbAdapter = DbAdapter.Postgres,
            SchemasToInclude = [PricingParametersDatabaseSchema.Name],
            TablesToIgnore = [new Respawn.Graph.Table(PricingParametersDatabaseSchema.Name, PricingParametersDatabaseSchema.MigrationsHistoryTable)],
        });
    }

    public async Task ResetDatabaseAsync()
    {
        await using var connection = new NpgsqlConnection(DatabaseConnectionString);
        await connection.OpenAsync();
        await respawner!.ResetAsync(connection);
    }

    public new async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await Task.WhenAll(postgres.DisposeAsync().AsTask(), nats.DisposeAsync().AsTask());
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:pricing-parameters-db", postgres.GetConnectionString());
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
