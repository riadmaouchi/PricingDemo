using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using HttpApiConventions;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace Gateway.Tests;

public sealed class ClientDirectoryTests : IAsyncLifetime
{
    private const string DeskIssuer = "https://desk.directory-tests.local";
    private const string ClientIssuer = "https://clients.directory-tests.local";
    private const string DeskAudience = "desk-api";
    private const string ClientAudience = "client-api";
    private static readonly SymmetricSecurityKey DeskKey = new(RandomNumberGenerator.GetBytes(32));
    private static readonly SymmetricSecurityKey ClientKey = new(RandomNumberGenerator.GetBytes(32));
    private static readonly ApiScope ReadAll = new("requests.read", "Read every request.");
    private static readonly ApiScope ReadOwn = new("requests.read-own", "Read the requests of the caller.") { IsOpenToClients = true };

    private WebApplication app = null!;
    private HttpClient http = null!;

    public async ValueTask InitializeAsync()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseTestServer();
        builder.Configuration["Authentication:Authority"] = DeskIssuer;
        builder.Configuration["Authentication:Audience"] = DeskAudience;
        builder.Configuration["Authentication:ClientDirectory:Issuer"] = ClientIssuer;
        builder.Configuration["Authentication:ClientDirectory:Authority"] = ClientIssuer;
        builder.Configuration["Authentication:ClientDirectory:Audience"] = ClientAudience;
        builder.AddApiSecurity([ReadAll, ReadOwn]);
        SignedBy(builder.Services, JwtBearerDefaults.AuthenticationScheme, DeskIssuer, DeskKey);
        SignedBy(builder.Services, ClientDirectoryAuthentication.BearerScheme, ClientIssuer, ClientKey);
        app = builder.Build();
        app.UseApiSecurity();
        app.MapGet("/all", () => Results.Ok()).RequireScope(ReadAll);
        app.MapGet("/own", () => Results.Ok()).RequireScope(ReadOwn);
        await app.StartAsync(TestContext.Current.CancellationToken);
        http = app.GetTestClient();
    }

    public async ValueTask DisposeAsync()
    {
        http.Dispose();
        await app.DisposeAsync();
    }

    private static void SignedBy(IServiceCollection services, string scheme, string issuer, SecurityKey key) =>
        services.PostConfigure<JwtBearerOptions>(scheme, options =>
        {
            var published = new OpenIdConnectConfiguration { Issuer = issuer };
            published.SigningKeys.Add(key);
            options.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(published);
        });

    private static string TokenOf(string issuer, string audience, SecurityKey key, params (string Type, object Value)[] claims) =>
        new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = issuer,
            Audience = audience,
            Expires = TestClock.Current.GetUtcNow().UtcDateTime.AddMinutes(5),
            Claims = claims.Append(("sub", "ada")).ToDictionary(claim => claim.Item1, claim => claim.Item2),
            SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256),
        });

    private async Task<HttpStatusCode> AnswerTo(string path, string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await http.SendAsync(request, TestContext.Current.CancellationToken);
        return response.StatusCode;
    }

    [Fact]
    public async Task A_trader_and_a_client_are_each_accepted_from_their_own_directory()
    {
        var trader = TokenOf(DeskIssuer, DeskAudience, DeskKey, ("scp", "requests.read"));
        var client = TokenOf(ClientIssuer, ClientAudience, ClientKey, ("scp", "requests.read-own"));

        (await AnswerTo("/all", trader)).ShouldBe(HttpStatusCode.OK);
        (await AnswerTo("/own", client)).ShouldBe(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData("scp")]
    [InlineData("scope")]
    [InlineData("roles")]
    public async Task A_client_never_reaches_what_only_the_desk_may_read_whatever_its_directory_grants(string claimType)
    {
        var client = TokenOf(ClientIssuer, ClientAudience, ClientKey, (claimType, "requests.read"));

        (await AnswerTo("/all", client)).ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task A_token_is_checked_with_the_key_and_the_audience_of_the_directory_it_names()
    {
        var forgedByAClient = TokenOf(DeskIssuer, DeskAudience, ClientKey, ("scp", "requests.read"));
        var forgedByTheDesk = TokenOf(ClientIssuer, ClientAudience, DeskKey, ("scp", "requests.read-own"));
        var forAnotherApplication = TokenOf(ClientIssuer, DeskAudience, ClientKey, ("scp", "requests.read-own"));
        var fromAnUnknownDirectory = TokenOf("https://elsewhere.local", ClientAudience, ClientKey, ("scp", "requests.read-own"));

        foreach (var token in new[] { forgedByAClient, forgedByTheDesk, forAnotherApplication, fromAnUnknownDirectory, "not-a-token" })
        {
            (await AnswerTo("/own", token)).ShouldBe(HttpStatusCode.Unauthorized);
        }
    }

    [Theory]
    [InlineData("Issuer")]
    [InlineData("Authority")]
    [InlineData("Audience")]
    public void A_client_directory_declared_in_part_stops_the_api_at_start(string onlySetting)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Configuration[$"Authentication:ClientDirectory:{onlySetting}"] = "a-value";

        Should.Throw<InvalidOperationException>(() => builder.AddApiSecurity([ReadOwn]));
    }
}
