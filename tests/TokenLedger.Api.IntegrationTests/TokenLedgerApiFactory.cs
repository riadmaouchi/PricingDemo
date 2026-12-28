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
using Respawn;
using Testcontainers.PostgreSql;
using TokenLedger.Adapters.Persistence;

namespace TokenLedger.Api.IntegrationTests;

public sealed class TokenLedgerApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly PostgreSqlContainer postgres = new PostgreSqlBuilder("postgres:18").WithWaitStrategy(Wait.ForUnixContainer().AddCustomWaitStrategy(new PostgresAcceptsConnections())).Build();
    private Respawner? respawner;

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
            SchemasToInclude = [TokenLedgerDatabaseSchema.Name],
            TablesToIgnore = [new Respawn.Graph.Table(TokenLedgerDatabaseSchema.Name, TokenLedgerDatabaseSchema.MigrationsHistoryTable)],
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
        builder.UseSetting("ConnectionStrings:token-ledger-db", postgres.GetConnectionString());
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
