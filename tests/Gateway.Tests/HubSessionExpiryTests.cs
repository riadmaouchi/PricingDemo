using System.Net.WebSockets;
using System.Security.Claims;
using System.Text;
using System.Text.Encodings.Web;
using Gateway.Authentication;
using Gateway.OptionChainStreaming;
using Gateway.PricingSheets;
using Gateway.QuoteRequests;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace Gateway.Tests;

public sealed class HubSessionExpiryTests
{
    private const string SessionScheme = "session";
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);
    private static readonly string[] AnswersToTheHandshake = ["{}", "{\"error\":\"Handshake was canceled.\"}"];
    private static readonly byte[] JsonHandshake = Encoding.UTF8.GetBytes("{\"protocol\":\"json\",\"version\":1}\u001e");

    private sealed class SessionThatEnded(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync() =>
            Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(
                new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "ada")], SessionScheme)),
                new AuthenticationProperties { ExpiresUtc = TestClock.Current.GetUtcNow().AddMinutes(-1) },
                SessionScheme)));
    }

    private static async Task<WebApplication> GatewayServingAsync(GatewayAudience audience)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddSignalR();
        builder.Services.AddMcpServer().WithHttpTransport();
        builder.Services.AddAuthentication(SessionScheme).AddScheme<AuthenticationSchemeOptions, SessionThatEnded>(SessionScheme, null);
        builder.Services.AddAuthorization(options => options.AddPolicy(DeskRoles.TraderPolicy, policy => policy.RequireAuthenticatedUser()));
        builder.Services.AddSingleton<TimeProvider>(TestClock.Current);
        builder.Services.AddSingleton(Substitute.For<IGrainFactory>());
        builder.Services.AddSingleton(Substitute.For<IOptionChainUpstream>());
        builder.Services.AddSingleton(Substitute.For<IUnderlyingVenues>());
        builder.Services.AddSingleton(Substitute.For<IChainPricingInputs>());
        builder.Services.AddSingleton(Substitute.For<IDeskVolatilityMarks>());
        builder.Services.AddSingleton<OptionChainFeeds>();
        builder.Services.AddSingleton<PricingSheetValuation>();
        builder.Services.AddSingleton<TraderStreamingMetrics>();
        var app = builder.Build();
        app.MapDeskEndpointsFor(audience);
        await app.StartAsync(TestContext.Current.CancellationToken);
        return app;
    }

    [Theory]
    [InlineData(GatewayAudience.Client, ClientOptionChainHub.Path)]
    [InlineData(GatewayAudience.Client, ClientQuoteRequestHub.Path)]
    [InlineData(GatewayAudience.Cockpit, ClientOptionChainHub.Path)]
    [InlineData(GatewayAudience.Cockpit, ClientQuoteRequestHub.Path)]
    public async Task A_hub_closes_the_connection_of_a_user_whose_session_has_ended(GatewayAudience audience, string path)
    {
        await using var gateway = await GatewayServingAsync(audience);
        var cancellationToken = TestContext.Current.CancellationToken;
        using var connection = await gateway.GetTestServer().CreateWebSocketClient().ConnectAsync(new Uri($"ws://localhost{path}"), cancellationToken);
        await connection.SendAsync(JsonHandshake, WebSocketMessageType.Text, true, cancellationToken);

        var received = await ReceivedUntilClosedAsync(connection, cancellationToken).WaitAsync(Patience, cancellationToken);

        AnswersToTheHandshake.ShouldContain(received.Split('\u001e')[0]);
        connection.State.ShouldBe(WebSocketState.CloseReceived);
    }

    private static async Task<string> ReceivedUntilClosedAsync(WebSocket connection, CancellationToken cancellationToken)
    {
        var received = new StringBuilder();
        var buffer = new byte[4_096];
        while (true)
        {
            var frame = await connection.ReceiveAsync(buffer, cancellationToken);
            if (frame.MessageType == WebSocketMessageType.Close)
            {
                return received.ToString();
            }

            received.Append(Encoding.UTF8.GetString(buffer, 0, frame.Count));
        }
    }
}
