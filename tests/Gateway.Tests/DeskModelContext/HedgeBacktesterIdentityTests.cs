using System.Net;
using System.Text;
using Gateway.DeskModelContext;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Gateway.Tests.DeskModelContext;

public sealed class HedgeBacktesterIdentityTests
{
    private sealed class IdentityAndBacktester : HttpMessageHandler
    {
        public string? TokenRequest { get; private set; }

        public string? Authorization { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri!.AbsolutePath == "/token")
            {
                TokenRequest = await request.Content!.ReadAsStringAsync(cancellationToken);
                return Answer("""{"access_token":"token-of-the-desk-model-context","token_type":"Bearer","expires_in":300}""");
            }

            Authorization = request.Headers.Authorization?.ToString();
            return Answer("""{"marketSamples":0,"periodTradedVolume":0,"hedges":[]}""");
        }

        private static HttpResponseMessage Answer(string body) => new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    }

    [Fact]
    public async Task The_backtester_is_called_with_the_identity_of_the_desk_model_context_limited_to_backtests()
    {
        var network = new IdentityAndBacktester();
        var builder = WebApplication.CreateSlimBuilder();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ServiceAuthentication:TokenEndpoint"] = "https://identity.desk-tests.local/token",
            ["ServiceAuthentication:ClientId"] = "desk-model-context",
            ["ServiceAuthentication:ClientSecret"] = Guid.NewGuid().ToString("N"),
        });
        builder.Services.ConfigureHttpClientDefaults(http => http.ConfigurePrimaryHttpMessageHandler(() => network));
        HedgeBacktester.AddTo(builder);
        await using var app = builder.Build();
        var hedge = new HedgeToReplay("BTC", "Buy", 1m, default, default, [], 60, null);

        await app.Services.GetRequiredService<HedgeBacktester>().ReplayAsync(hedge, TestContext.Current.CancellationToken);

        network.Authorization.ShouldBe("Bearer token-of-the-desk-model-context");
        network.TokenRequest!.ShouldContain("grant_type=client_credentials");
        network.TokenRequest!.ShouldContain("scope=backtests.run");
    }
}
