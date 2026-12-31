using System.Net;
using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json;
using Gateway.ClientApi;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Quoting.Contracts;

namespace Gateway.Tests;

public sealed class ClientApiTests : IAsyncLifetime
{
    private const string Authority = "https://identity.desk-tests.local/realms/pricing";
    private const string Trading = "quote-requests.trade";
    private const string Browsing = "instruments.read";
    private static readonly SymmetricSecurityKey SigningKey = new(RandomNumberGenerator.GetBytes(32));
    private static readonly Guid RequestId = Guid.NewGuid();
    private static readonly Guid OptionId = Guid.NewGuid();
    private static readonly Guid FarOptionId = Guid.NewGuid();
    private static readonly DateOnly Expiry = new(2027, 3, 26);
    private static readonly DateOnly FarExpiry = new(2027, 6, 25);
    private static readonly DateTimeOffset ValidUntil = new(2027, 1, 4, 10, 0, 2, TimeSpan.Zero);

    private readonly IGrainFactory grains = Substitute.For<IGrainFactory>();
    private readonly IQuoteStreamGrain stream = Substitute.For<IQuoteStreamGrain>();
    private readonly InstrumentsDouble instruments = new();
    private WebApplication app = null!;
    private HttpClient client = null!;

    private static string RequestPath => $"/v1/quote-requests/{RequestId}";

    private static object Terms => new { option = new { optionId = OptionId, underlyingSymbol = "btc", expiryDate = "2027-03-26", strike = 60_000, right = "Call" }, quantity = 2.5 };

    private static QuoteStreamView RequestOf(string clientId) =>
        new(RequestId, clientId, OptionId, "BTC", Expiry, 60_000m, "Call", 2.5m, "Streaming", "Manual", 2, 1,
            3_590.5m, 3_615m, 7, ValidUntil, 3_601.3, 5m, ValidUntil.AddMinutes(2), null, null, 0, 0, 3_600m, 3_610m, null, [], "Option", []);

    public async ValueTask InitializeAsync()
    {
        grains.GetGrain<IQuoteStreamGrain>(RequestId, Arg.Any<string?>()).Returns(stream);
        stream.DescribeAsync().Returns(RequestOf("ada"));
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["Authentication:Authority"] = Authority });
        builder.AddClientApi();
        builder.Services.AddSingleton(grains);
        builder.Services.AddSingleton<TimeProvider>(TestClock.Current);
        builder.Services.AddHttpClient<ListedOptions>(options => options.BaseAddress = new Uri("http://instruments-api")).ConfigurePrimaryHttpMessageHandler(() => instruments);
        builder.Services.Configure<JwtBearerOptions>(ClientApiAccess.BearerScheme, options =>
        {
            options.Configuration = new OpenIdConnectConfiguration { Issuer = Authority };
            options.TokenValidationParameters.IssuerSigningKey = SigningKey;
            options.TokenValidationParameters.LifetimeValidator = (_, expires, _, _) => expires > TestClock.Current.GetUtcNow().UtcDateTime;
        });
        app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapClientApi();
        app.MapGet("/bff/desk-only", () => "never part of the client contract");
        await app.StartAsync(TestContext.Current.CancellationToken);
        client = app.GetTestClient();
        SignInAs("ada");
    }

    public async ValueTask DisposeAsync()
    {
        client.Dispose();
        instruments.Dispose();
        await app.DisposeAsync();
    }

    private void SignInAs(string subject, string audience = ClientApiAccess.Audience, string role = "client", string scope = $"{Trading} {Browsing}", TimeSpan? lifetime = null, string? name = null) =>
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Authority,
            Audience = audience,
            IssuedAt = TestClock.Current.GetUtcNow().UtcDateTime,
            NotBefore = TestClock.Current.GetUtcNow().UtcDateTime,
            Expires = TestClock.Current.GetUtcNow().UtcDateTime + (lifetime ?? TimeSpan.FromMinutes(5)),
            Claims = new Dictionary<string, object>(name is null ? [] : [new KeyValuePair<string, object>("name", name)])
            {
                ["sub"] = subject,
                ["preferred_username"] = "ada-trading",
                ["desk_roles"] = new[] { role },
                ["scope"] = scope,
            },
            SigningCredentials = new SigningCredentials(SigningKey, SecurityAlgorithms.HmacSha256),
        }));

    private async Task<(HttpStatusCode Status, JsonElement Body)> SendAsync(HttpMethod method, string path, object? body = null)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Content = body is null ? null : JsonContent.Create(body);
        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        return (response.StatusCode, text.Length == 0 ? default : JsonElement.Parse(text));
    }

    [Fact]
    public async Task A_client_asks_for_a_price_under_its_own_identity()
    {
        stream.OpenAsync(Arg.Any<StreamRequest>()).Returns(RequestOf("ada"));

        var (status, body) = await SendAsync(HttpMethod.Put, RequestPath, Terms);

        status.ShouldBe(HttpStatusCode.OK);
        await stream.Received(1).OpenAsync(new StreamRequest("ada", OptionId, "BTC", Expiry, 60_000m, "Call", 2.5m, ClientName: "ada-trading"));
        body.GetProperty("status").GetString().ShouldBe("Streaming");
        var price = body.GetProperty("price");
        (price.GetProperty("version").GetInt64(), price.GetProperty("bid").GetDecimal(), price.GetProperty("ask").GetDecimal()).ShouldBe((7, 3_590.5m, 3_615m));
        price.GetProperty("validUntil").GetDateTimeOffset().ShouldBe(ValidUntil);
        body.GetProperty("option").GetProperty("right").GetString().ShouldBe("Call");
        body.GetProperty("trade").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task The_desk_reads_the_name_of_the_client_rather_than_its_account()
    {
        stream.OpenAsync(Arg.Any<StreamRequest>()).Returns(RequestOf("ada"));
        SignInAs("ada", name: "Ada Capital");

        await SendAsync(HttpMethod.Put, RequestPath, Terms);

        await stream.Received(1).OpenAsync(Arg.Is<StreamRequest>(request => request.ClientName == "Ada Capital"));
    }

    [Fact]
    public async Task A_client_never_receives_how_the_desk_priced_it()
    {
        var (_, body) = await SendAsync(HttpMethod.Get, RequestPath);

        body.EnumerateObject().Select(field => field.Name).ShouldBe(
            ["requestId", "option", "quantity", "hedgesDelta", "status", "price", "expiresAt", "trade", "rejectionReason", "legs"]);
        body.GetRawText().ShouldNotContain("3601.3");
        body.GetRawText().ShouldNotContain("3610");
    }

    [Theory]
    [InlineData("grace", 2.5)]
    [InlineData("ada", 3)]
    public async Task An_identifier_already_used_for_something_else_is_refused_without_showing_what_it_names(string clientId, double quantity)
    {
        stream.OpenAsync(Arg.Any<StreamRequest>()).Returns(RequestOf(clientId) with { Quantity = (decimal)quantity });

        var (status, body) = await SendAsync(HttpMethod.Put, RequestPath, Terms);

        status.ShouldBe(HttpStatusCode.Conflict);
        body.TryGetProperty("price", out _).ShouldBeFalse();
    }

    [Fact]
    public async Task A_request_the_desk_refuses_tells_why()
    {
        stream.OpenAsync(Arg.Any<StreamRequest>()).ThrowsAsync(new QuoteRequestRefusedException("TooManyOpenStreams"));

        var (status, body) = await SendAsync(HttpMethod.Put, RequestPath, Terms);

        (status, body.GetProperty("detail").GetString()).ShouldBe((HttpStatusCode.Conflict, "TooManyOpenStreams"));
    }

    [Fact]
    public async Task Terms_that_describe_no_request_never_reach_the_desk()
    {
        var (status, problem) = await SendAsync(HttpMethod.Put, RequestPath, new { quantity = 1 });
        status.ShouldBe(HttpStatusCode.BadRequest);
        problem.GetProperty("errors").GetProperty("option").GetArrayLength().ShouldBe(1);
        (await SendAsync(HttpMethod.Put, RequestPath, new { option = new { optionId = OptionId, expiryDate = "2027-03-26", strike = 1, right = "Put" }, quantity = 1 })).Status.ShouldBe(HttpStatusCode.BadRequest);
        (await SendAsync(HttpMethod.Put, RequestPath, new { option = new { optionId = OptionId, underlyingSymbol = "BTC", expiryDate = "2027-03-26", strike = 1, right = "Put" }, quantity = 0 })).Status.ShouldBe(HttpStatusCode.BadRequest);
        await stream.DidNotReceive().OpenAsync(Arg.Any<StreamRequest>());

        stream.OpenAsync(Arg.Any<StreamRequest>()).ThrowsAsync(new ArgumentException("not an option of this chain"));
        var refused = await SendAsync(HttpMethod.Put, RequestPath, Terms);
        (refused.Status, refused.Body.GetProperty("errors").GetProperty("option")[0].GetString()).ShouldBe((HttpStatusCode.BadRequest, "not an option of this chain"));
    }

    [Fact]
    public async Task A_client_trades_the_price_it_saw_whole_or_in_part()
    {
        var tradeId = Guid.NewGuid();
        stream.AcceptAsync(7, "Buy", 3_615m).Returns(new AcceptanceOutcome(true, null, tradeId, 3_614m));
        stream.AcceptPartAsync(7, "Sell", 3_590.5m, 1m).Returns(new AcceptanceOutcome(false, "NetDollarDeltaTooLarge", null, null, 0.5m));

        var (status, traded) = await SendAsync(HttpMethod.Post, $"{RequestPath}/acceptance", new { priceVersion = 7, side = "Buy", price = 3_615 });
        var (_, refused) = await SendAsync(HttpMethod.Post, $"{RequestPath}/acceptance", new { priceVersion = 7, side = "Sell", price = 3_590.5, quantity = 1 });

        status.ShouldBe(HttpStatusCode.OK);
        (traded.GetProperty("isTraded").GetBoolean(), traded.GetProperty("tradeId").GetGuid(), traded.GetProperty("price").GetDecimal()).ShouldBe((true, tradeId, 3_614m));
        (refused.GetProperty("isTraded").GetBoolean(), refused.GetProperty("refusal").GetString(), refused.GetProperty("acceptableQuantity").GetDecimal()).ShouldBe((false, "NetDollarDeltaTooLarge", 0.5m));
    }

    [Fact]
    public async Task A_program_is_told_what_became_of_a_trade_the_store_did_not_confirm()
    {
        stream.AcceptAsync(7, "Buy", 3_615m).Returns(new AcceptanceOutcome(false, AcceptanceOutcome.Unconfirmed, null, null));

        var (_, answer) = await SendAsync(HttpMethod.Post, $"{RequestPath}/acceptance", new { priceVersion = 7, side = "Buy", price = 3_615 });

        (answer.GetProperty("isTraded").GetBoolean(), answer.GetProperty("refusal").GetString()).ShouldBe((false, AcceptanceOutcome.NotRecorded));
    }

    [Fact]
    public async Task A_client_never_trades_without_saying_the_side_and_the_price_it_saw()
    {
        (await SendAsync(HttpMethod.Post, $"{RequestPath}/acceptance", new { priceVersion = 7, side = "Buy" })).Status.ShouldBe(HttpStatusCode.BadRequest);
        (await SendAsync(HttpMethod.Post, $"{RequestPath}/acceptance", new { priceVersion = 7, price = 3_615 })).Status.ShouldBe(HttpStatusCode.BadRequest);

        await stream.DidNotReceiveWithAnyArgs().AcceptAsync(default, default!, default);
    }

    [Fact]
    public async Task A_traded_request_shows_its_trade()
    {
        stream.DescribeAsync().Returns(RequestOf("ada") with { Status = "Accepted", TradeSide = "Buy", TradePrice = 3_614m });

        var trade = (await SendAsync(HttpMethod.Get, RequestPath)).Body.GetProperty("trade");

        (trade.GetProperty("side").GetString(), trade.GetProperty("price").GetDecimal()).ShouldBe(("Buy", 3_614m));
    }

    [Fact]
    public async Task A_client_cancels_its_request()
    {
        (await SendAsync(HttpMethod.Delete, RequestPath)).Status.ShouldBe(HttpStatusCode.NoContent);

        await stream.Received(1).CancelAsync();
    }

    [Fact]
    public async Task A_request_of_another_client_and_one_that_never_existed_look_the_same_and_nothing_is_done_to_them()
    {
        (HttpMethod Method, string Path, object? Body)[] calls =
        [
            (HttpMethod.Get, RequestPath, null),
            (HttpMethod.Get, $"{RequestPath}/prices", null),
            (HttpMethod.Post, $"{RequestPath}/acceptance", new { priceVersion = 7, side = "Buy", price = 3_615 }),
            (HttpMethod.Delete, RequestPath, null),
        ];
        SignInAs("grace");
        foreach (var call in calls)
        {
            (await SendAsync(call.Method, call.Path, call.Body)).Status.ShouldBe(HttpStatusCode.NotFound);
        }

        stream.DescribeAsync().ThrowsAsync(new QuoteStreamUnavailableException());
        SignInAs("ada");
        foreach (var call in calls)
        {
            (await SendAsync(call.Method, call.Path, call.Body)).Status.ShouldBe(HttpStatusCode.NotFound);
        }

        await stream.DidNotReceiveWithAnyArgs().AcceptAsync(default, default!, default);
        await stream.DidNotReceive().CancelAsync();
    }

    [Fact]
    public async Task Each_change_of_a_price_is_one_event()
    {
        stream.WatchAsync(Arg.Any<CancellationToken>()).Returns(_ => Prices(RequestOf("ada"), RequestOf("ada") with { QuoteVersion = 8 }));

        using var response = await client.GetAsync($"{RequestPath}/prices", TestContext.Current.CancellationToken);
        var events = (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Split("\n\n", StringSplitOptions.RemoveEmptyEntries);

        response.Content.Headers.ContentType?.MediaType.ShouldBe("text/event-stream");
        events.Length.ShouldBe(2);
        events[0].ShouldStartWith("event: price\ndata: {");
        events[1].ShouldContain("\"version\":8");
    }

    [Fact]
    public async Task Prices_stop_when_the_token_that_opened_them_expires()
    {
        SignInAs("ada", lifetime: TimeSpan.FromSeconds(3));
        stream.WatchAsync(Arg.Any<CancellationToken>()).Returns(call => PricesUntilCancelled(RequestOf("ada"), call.Arg<CancellationToken>()));

        var events = await client.GetStringAsync($"{RequestPath}/prices", TestContext.Current.CancellationToken);

        events.Split("\n\n", StringSplitOptions.RemoveEmptyEntries).ShouldHaveSingleItem();
    }

    [Theory]
    [InlineData("pricing-gateway", "client", Trading, HttpStatusCode.Unauthorized)]
    [InlineData(ClientApiAccess.Audience, "trader", Trading, HttpStatusCode.Forbidden)]
    [InlineData(ClientApiAccess.Audience, "client", Browsing, HttpStatusCode.Forbidden)]
    public async Task Only_a_client_token_issued_for_this_api_and_for_trading_asks_for_prices(string audience, string role, string scope, HttpStatusCode expected)
    {
        SignInAs("ada", audience, role, scope);

        (await SendAsync(HttpMethod.Put, RequestPath, Terms)).Status.ShouldBe(expected);
        client.DefaultRequestHeaders.Authorization = null;
        (await SendAsync(HttpMethod.Put, RequestPath, Terms)).Status.ShouldBe(HttpStatusCode.Unauthorized);
        await stream.DidNotReceive().OpenAsync(Arg.Any<StreamRequest>());
    }

    [Fact]
    public async Task The_options_of_a_chain_are_read_with_the_rights_of_the_caller_and_without_the_venues_that_list_them()
    {
        instruments.Answer = JsonSerializer.Serialize(new[]
        {
            new { optionId = OptionId, symbol = "BTC-CALL", underlyingSymbol = "BTC", right = 0, strike = 60_000, expiryDate = "2027-03-26", venueListings = Array.Empty<object>() },
            new { optionId = RequestId, symbol = "BTC-PUT", underlyingSymbol = "BTC", right = 1, strike = 60_000, expiryDate = "2027-03-26", venueListings = Array.Empty<object>() },
        });

        var (status, chain) = await SendAsync(HttpMethod.Get, "/v1/option-chains/BTC/2027-03-26");

        status.ShouldBe(HttpStatusCode.OK);
        chain.EnumerateArray().Select(option => (option.GetProperty("optionId").GetGuid(), option.GetProperty("right").GetString())).ShouldBe([(OptionId, "Call"), (RequestId, "Put")]);
        chain[0].TryGetProperty("venueListings", out _).ShouldBeFalse();
        instruments.Asked.ShouldBe(["/v1/option-chains/BTC/2027-03-26"]);
        instruments.Authorization.ShouldBe(client.DefaultRequestHeaders.Authorization?.ToString());
    }

    [Fact]
    public async Task The_expiries_of_an_underlying_are_listed()
    {
        instruments.Answer = """["2027-03-26","2027-06-25"]""";

        var (_, expiries) = await SendAsync(HttpMethod.Get, "/v1/underlyings/BTC/expiries");

        expiries.EnumerateArray().Select(expiry => expiry.GetString()).ShouldBe(["2027-03-26", "2027-06-25"]);
        instruments.Asked.ShouldBe(["/v1/underlyings/BTC/expiries"]);
    }

    [Fact]
    public async Task Options_that_cannot_be_read_are_unavailable_and_never_an_empty_chain()
    {
        instruments.Status = HttpStatusCode.BadGateway;
        (await SendAsync(HttpMethod.Get, "/v1/option-chains/BTC/2027-03-26")).Status.ShouldBe(HttpStatusCode.ServiceUnavailable);
        (await SendAsync(HttpMethod.Get, "/v1/underlyings/BTC/expiries")).Status.ShouldBe(HttpStatusCode.ServiceUnavailable);

        instruments.IsUnreachable = true;
        (await SendAsync(HttpMethod.Get, "/v1/option-chains/BTC/2027-03-26")).Status.ShouldBe(HttpStatusCode.ServiceUnavailable);

        SignInAs("ada", scope: Trading);
        (await SendAsync(HttpMethod.Get, "/v1/option-chains/BTC/2027-03-26")).Status.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task The_document_of_the_api_is_public()
    {
        client.DefaultRequestHeaders.Authorization = null;

        var (status, document) = await SendAsync(HttpMethod.Get, "/v1/openapi.json");

        status.ShouldBe(HttpStatusCode.OK);
        document.GetProperty("paths").EnumerateObject().Select(path => path.Name).ShouldBe(
        [
            "/v1/underlyings/{underlyingSymbol}/expiries",
            "/v1/option-chains/{underlyingSymbol}/{expiryDate}",
            "/v1/quote-requests/{requestId}",
            "/v1/quote-requests/{requestId}/prices",
            "/v1/quote-requests/{requestId}/acceptance",
            "/v1/parent-orders",
            "/v1/parent-orders/{orderId}",
        ], ignoreOrder: true);
    }

    private static object LegOn(Guid optionId, string side, int ratio = 1, string underlyingSymbol = "btc", string expiryDate = "2027-03-26") =>
        new { option = new { optionId, underlyingSymbol, expiryDate, strike = 60_000, right = "Call" }, side, ratio };

    private static QuoteStreamView CalendarOf(string clientId, int ratio = 2) =>
        RequestOf(clientId) with
        {
            StrategyName = "Strategy",
            Legs = [new StrategyLegRequest(OptionId, 60_000m, "Call", 1, "Sell", Expiry), new StrategyLegRequest(FarOptionId, 60_000m, "Call", ratio, "Buy", FarExpiry)],
        };

    [Fact]
    public async Task A_client_asks_for_one_price_on_a_package_and_reads_its_legs_back()
    {
        StreamRequest? asked = null;
        stream.OpenAsync(Arg.Do<StreamRequest>(request => asked = request)).Returns(CalendarOf("ada"));

        var (status, body) = await SendAsync(HttpMethod.Put, RequestPath, new { legs = new[] { LegOn(OptionId, "Sell"), LegOn(FarOptionId, "Buy", 2, expiryDate: "2027-06-25") }, quantity = 2.5 });

        status.ShouldBe(HttpStatusCode.OK);
        var request = asked.ShouldNotBeNull();
        (request.OptionId, request.UnderlyingSymbol, request.ExpiryDate, request.Quantity).ShouldBe((OptionId, "BTC", Expiry, 2.5m));
        request.Legs.ShouldBe([new StrategyLegRequest(OptionId, 60_000m, "Call", 1, "Sell", Expiry), new StrategyLegRequest(FarOptionId, 60_000m, "Call", 2, "Buy", FarExpiry)]);
        body.GetProperty("legs").EnumerateArray()
            .Select(leg => (leg.GetProperty("option").GetProperty("optionId").GetGuid(), leg.GetProperty("option").GetProperty("expiryDate").GetString(), leg.GetProperty("side").GetString(), leg.GetProperty("ratio").GetInt32()))
            .ShouldBe([(OptionId, "2027-03-26", "Sell", 1), (FarOptionId, "2027-06-25", "Buy", 2)]);
    }

    [Fact]
    public async Task An_identifier_naming_a_package_is_refused_for_its_first_option_alone_and_for_other_ratios()
    {
        stream.OpenAsync(Arg.Any<StreamRequest>()).Returns(CalendarOf("ada", ratio: 3));

        (await SendAsync(HttpMethod.Put, RequestPath, Terms)).Status.ShouldBe(HttpStatusCode.Conflict);
        (await SendAsync(HttpMethod.Put, RequestPath, new { legs = new[] { LegOn(OptionId, "Sell"), LegOn(FarOptionId, "Buy", 2, expiryDate: "2027-06-25") }, quantity = 2.5 })).Status.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task A_single_option_kept_with_its_own_leg_is_not_shown_as_a_package()
    {
        stream.DescribeAsync().Returns(RequestOf("ada") with { Legs = [new StrategyLegRequest(OptionId, 60_000m, "Call", 1, "Buy", Expiry)] });

        (await SendAsync(HttpMethod.Get, RequestPath)).Body.GetProperty("legs").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task Legs_that_describe_no_package_never_reach_the_desk()
    {
        object?[][] packages =
        [
            [LegOn(OptionId, "Buy")],
            [.. Enumerable.Range(0, 5).Select(_ => LegOn(Guid.NewGuid(), "Buy"))],
            [LegOn(OptionId, "Buy"), null],
            [LegOn(OptionId, "Buy"), new { side = "Sell", ratio = 1 }],
            [LegOn(OptionId, "Buy"), new { option = new { optionId = FarOptionId, underlyingSymbol = "BTC", expiryDate = "2027-06-25", strike = 1, right = "Put" } }],
            [LegOn(OptionId, "Buy"), LegOn(FarOptionId, "Sell", underlyingSymbol: "ETH")],
        ];
        foreach (var legs in packages)
        {
            var (status, problem) = await SendAsync(HttpMethod.Put, RequestPath, new { legs, quantity = 1 });
            status.ShouldBe(HttpStatusCode.BadRequest);
            problem.GetProperty("errors").GetProperty("legs").GetArrayLength().ShouldBe(1);
        }

        object[] pair = [LegOn(OptionId, "Buy"), LegOn(FarOptionId, "Sell")];
        var both = await SendAsync(HttpMethod.Put, RequestPath, new { option = new { optionId = OptionId, underlyingSymbol = "BTC", expiryDate = "2027-03-26", strike = 1, right = "Put" }, legs = pair, quantity = 1 });
        both.Body.GetProperty("errors").TryGetProperty("legs", out _).ShouldBeTrue();
        await stream.DidNotReceive().OpenAsync(Arg.Any<StreamRequest>());

        stream.OpenAsync(Arg.Any<StreamRequest>()).ThrowsAsync(new ArgumentException("a ratio is at most 10"));
        var refused = await SendAsync(HttpMethod.Put, RequestPath, new { legs = pair, quantity = 1 });
        refused.Body.GetProperty("errors").GetProperty("legs")[0].GetString().ShouldBe("a ratio is at most 10");
    }

    [Theory]
    [InlineData("Client", "true", true)]
    [InlineData("Client", "false", false)]
    [InlineData("Client", null, false)]
    [InlineData("Cockpit", "true", false)]
    public void The_api_is_offered_only_on_the_client_site_and_only_once_turned_on(string audience, string? offered, bool expected) =>
        ClientApiAccess.IsOffered(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            [DeskAudience.SettingName] = audience,
            [ClientApiAccess.OfferedSetting] = offered,
        }).Build()).ShouldBe(expected);

    private static async IAsyncEnumerable<QuoteStreamView> Prices(params QuoteStreamView[] views)
    {
        await Task.Yield();
        foreach (var view in views)
        {
            yield return view;
        }
    }

    private static async IAsyncEnumerable<QuoteStreamView> PricesUntilCancelled(QuoteStreamView view, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        yield return view;
        await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
    }

    private sealed class InstrumentsDouble : HttpMessageHandler
    {
        public string Answer { get; set; } = "[]";

        public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;

        public bool IsUnreachable { get; set; }

        public string? Authorization { get; private set; }

        public List<string> Asked { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Asked.Add(request.RequestUri!.AbsolutePath);
            Authorization = request.Headers.Authorization?.ToString();
            return IsUnreachable
                ? throw new HttpRequestException("instruments is down")
                : Task.FromResult(new HttpResponseMessage(Status) { Content = new StringContent(Answer, System.Text.Encoding.UTF8, "application/json") });
        }
    }
}
