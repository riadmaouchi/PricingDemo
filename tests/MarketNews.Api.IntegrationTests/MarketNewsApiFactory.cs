using ContainerReadiness;
using DotNet.Testcontainers.Builders;
using MarketNews.Adapters.Persistence;
using MarketNews.Adapters.Refreshing;
using MarketNews.UseCases;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Npgsql;
using Respawn;
using Testcontainers.PostgreSql;

namespace MarketNews.Api.IntegrationTests;

public sealed class MarketNewsApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly PostgreSqlContainer postgres = new PostgreSqlBuilder("postgres:18").WithWaitStrategy(Wait.ForUnixContainer().AddCustomWaitStrategy(new PostgresAcceptsConnections())).Build();
    private Respawner? respawner;

    public AnnouncedNews Announced { get; } = new();

    public string DatabaseConnectionString => postgres.GetConnectionString();

    public async ValueTask InitializeAsync()
    {
        await postgres.StartAsync();
        _ = Services;
        await using var connection = new NpgsqlConnection(DatabaseConnectionString);
        await connection.OpenAsync();
        respawner = await Respawner.CreateAsync(connection, new RespawnerOptions
        {
            DbAdapter = DbAdapter.Postgres,
            SchemasToInclude = [MarketNewsDatabaseSchema.Name],
            TablesToIgnore = [new Respawn.Graph.Table(MarketNewsDatabaseSchema.Name, MarketNewsDatabaseSchema.MigrationsHistoryTable)],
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
        await postgres.DisposeAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:market-news-db", postgres.GetConnectionString());
        builder.UseSetting("Authentication:Authority", TestAccessTokens.Issuer);
        builder.UseSetting("Authentication:Audience", TestAccessTokens.Audience);
        builder.ConfigureTestServices(services =>
        {
            foreach (var refreshing in services.Where(service => service.ServiceType == typeof(IHostedService) && service.ImplementationType?.BaseType == typeof(NewsRefreshService)).ToList())
            {
                services.Remove(refreshing);
            }

            services.RemoveAll<IEconomicEventSource>().AddSingleton<IEconomicEventSource>(Announced);
            services.RemoveAll<IVenueAnnouncementSource>().AddSingleton<IVenueAnnouncementSource>(Announced);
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
