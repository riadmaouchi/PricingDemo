using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Gateway.DeskModelContext;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace Gateway.Tests.DeskModelContext;

public sealed class DeskModelContextEndpointTests : IAsyncLifetime
{
    private const string Authority = "https://identity.desk-tests.local/realms/pricing";
    private static readonly SymmetricSecurityKey SigningKey = new(RandomNumberGenerator.GetBytes(32));

    private WebApplication app = null!;
    private HttpClient client = null!;

    public async ValueTask InitializeAsync()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["Authentication:Authority"] = Authority });
        builder.AddDeskModelContext();
        builder.Services.PostConfigure<JwtBearerOptions>(DeskModelContextEndpoint.BearerScheme, options =>
        {
            options.Configuration = new OpenIdConnectConfiguration { Issuer = Authority };
            options.TokenValidationParameters.IssuerSigningKey = SigningKey;
        });
        app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapDeskModelContext();
        await app.StartAsync(TestContext.Current.CancellationToken);
        client = app.GetTestClient();
    }

    public async ValueTask DisposeAsync()
    {
        client.Dispose();
        await app.DisposeAsync();
    }

    private static string TokenFor(string audience, params string[] deskRoles) =>
        new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Authority,
            Audience = audience,
            Expires = TestClock.Current.GetUtcNow().UtcDateTime.AddMinutes(5),
            Claims = new Dictionary<string, object> { ["sub"] = "desk-tests", ["desk_roles"] = deskRoles },
            SigningCredentials = new SigningCredentials(SigningKey, SecurityAlgorithms.HmacSha256),
        });

    private async Task<HttpResponseMessage> ListToolsAsync(string? token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, DeskModelContextEndpoint.Path);
        request.Content = new StringContent("""{"jsonrpc":"2.0","id":1,"method":"tools/list","params":{}}""", Encoding.UTF8, "application/json");
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    private static JsonElement JsonRpcResultOf(string body)
    {
        var json = body.Split('\n').Select(line => line.Trim()).FirstOrDefault(line => line.StartsWith("data:", StringComparison.Ordinal))?["data:".Length..] ?? body;
        return JsonElement.Parse(json).GetProperty("result");
    }

    [Fact]
    public async Task A_call_without_a_token_is_refused_and_points_to_the_protected_resource_metadata()
    {
        using var response = await ListToolsAsync(token: null);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        response.Headers.WwwAuthenticate.ToString().ShouldContain("resource_metadata=");
    }

    [Fact]
    public async Task The_protected_resource_metadata_names_keycloak_and_the_desk_scope()
    {
        using var unauthorized = await ListToolsAsync(token: null);
        var header = unauthorized.Headers.WwwAuthenticate.ToString();
        var metadataUri = header[(header.IndexOf("resource_metadata=\"", StringComparison.Ordinal) + "resource_metadata=\"".Length)..].Split('"')[0];

        var metadata = JsonElement.Parse(await client.GetStringAsync(new Uri(metadataUri).PathAndQuery, TestContext.Current.CancellationToken));

        metadata.GetProperty("authorization_servers").EnumerateArray().Select(server => server.GetString()).ShouldBe([Authority]);
        metadata.GetProperty("scopes_supported").EnumerateArray().Select(scope => scope.GetString()).ShouldBe([DeskModelContextEndpoint.Scope]);
    }

    [Fact]
    public async Task A_token_for_another_audience_is_refused()
    {
        using var response = await ListToolsAsync(TokenFor("pricing-gateway", "trader"));

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_client_without_the_trader_role_is_forbidden()
    {
        using var response = await ListToolsAsync(TokenFor(DeskModelContextEndpoint.Audience, "client"));

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task A_trader_sees_only_read_only_desk_tools()
    {
        using var response = await ListToolsAsync(TokenFor(DeskModelContextEndpoint.Audience, "client", "trader"));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var tools = JsonRpcResultOf(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).GetProperty("tools").EnumerateArray().ToArray();
        tools.Select(tool => tool.GetProperty("name").GetString()).Order().ShouldBe(["backtest_hedge", "describe_desk_quoting", "describe_forward_curve", "describe_hedge_orders", "describe_option_chain", "describe_venues", "describe_volatility_surface", "surface_volatility_at", "value_unlisted_option"]);
        tools.ShouldAllBe(tool => tool.GetProperty("annotations").GetProperty("readOnlyHint").GetBoolean());
    }
}
