using System.Security.Claims;
using Gateway.ClientApi;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using Quoting.Contracts;
using System.Net;
using System.Text.Json;

namespace Gateway.Tests;

public sealed class ClientParentOrdersTests : IAsyncLifetime
{
    private static readonly Guid OrderId = Guid.NewGuid();
    private static readonly Guid OptionId = Guid.NewGuid();
    private static readonly DateTimeOffset Now = new(2027, 1, 4, 10, 0, 0, TimeSpan.Zero);
    private static readonly ParentOrderTerms Started = new("ada", OptionId, "BTC", new DateOnly(2027, 3, 26), 60_000m, "Call", "Buy", 10m, 0.5m, Now.AddMinutes(-5), Now.AddMinutes(55), 3_650m, "ada-trading");

    private readonly IGrainFactory grains = Substitute.For<IGrainFactory>();
    private readonly IClientParentOrderGrain order = Substitute.For<IClientParentOrderGrain>();
    private readonly FakeTimeProvider clock = new(Now);
    private WebApplication app = null!;
    private HttpClient client = null!;
    private string caller = "ada";

    private static string OrderPath => $"/v1/parent-orders/{OrderId}";

    private static ParentOrderView ViewOf(ParentOrderTerms? terms, string? refusal = null) =>
        new(OrderId, terms, "Working", 1.5m, 3_612.25m, Guid.NewGuid(), [new ParentOrderTradeLine(OptionId, 1.5m, 3_612.25m, Now)], refusal, ["Pause"]);

    private static Dictionary<string, object?> Request(params (string Field, object? Value)[] changes)
    {
        var request = new Dictionary<string, object?>
        {
            ["option"] = new { optionId = OptionId, underlyingSymbol = " btc", expiryDate = "2027-03-26", strike = 60_000, right = "Call" },
            ["side"] = "Buy",
            ["quantity"] = 10,
            ["quantityStep"] = 0.5,
            ["durationInMinutes"] = 60,
            ["limitPrice"] = 3_650,
        };
        foreach (var (field, value) in changes)
        {
            request[field] = value;
        }

        return request;
    }

    public async ValueTask InitializeAsync()
    {
        grains.GetGrain<IClientParentOrderGrain>(OrderId, Arg.Any<string?>()).Returns(order);
        order.StartAsync(Arg.Any<ParentOrderTerms>()).Returns(ViewOf(Started));
        order.DescribeAsync().Returns(ViewOf(Started));
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddSingleton(grains);
        builder.Services.AddSingleton<TimeProvider>(clock);
        app = builder.Build();
        app.Use((HttpContext context, RequestDelegate next) =>
        {
            context.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", caller), new Claim("preferred_username", $"{caller}-trading")], "test"));
            return next(context);
        });
        app.MapGroup("/v1").MapClientParentOrderEndpoints();
        await app.StartAsync(TestContext.Current.CancellationToken);
        client = app.GetTestClient();
    }

    public async ValueTask DisposeAsync()
    {
        client.Dispose();
        await app.DisposeAsync();
    }

    private async Task<(HttpStatusCode Status, JsonElement Body)> SendAsync(HttpMethod method, string path, object? body = null)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Content = body is null ? null : JsonContent.Create(body);
        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        return (response.StatusCode, JsonElement.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)));
    }

    [Fact]
    public async Task A_client_has_a_quantity_worked_over_a_duration_from_now()
    {
        var (status, body) = await SendAsync(HttpMethod.Put, OrderPath, Request());

        status.ShouldBe(HttpStatusCode.OK);
        await order.Received(1).StartAsync(Started with { StartsAt = Now, EndsAt = Now.AddMinutes(60) });
        (body.GetProperty("state").GetString(), body.GetProperty("side").GetString(), body.GetProperty("quantityDone").GetDecimal(), body.GetProperty("averagePrice").GetDecimal()).ShouldBe(("Working", "Buy", 1.5m, 3_612.25m));
        body.GetProperty("trades")[0].GetProperty("price").GetDecimal().ShouldBe(3_612.25m);
        body.EnumerateObject().Select(field => field.Name).ShouldBe(
            ["orderId", "option", "side", "quantity", "quantityStep", "limitPrice", "startsAt", "endsAt", "state", "quantityDone", "averagePrice", "trades"]);
    }

    [Fact]
    public async Task An_order_sent_again_later_is_the_one_already_started()
    {
        clock.Advance(TimeSpan.FromMinutes(3));

        var (status, body) = await SendAsync(HttpMethod.Put, OrderPath, Request());

        status.ShouldBe(HttpStatusCode.OK);
        body.GetProperty("startsAt").GetDateTimeOffset().ShouldBe(Started.StartsAt);
    }

    [Theory]
    [InlineData("quantity", 11)]
    [InlineData("quantityStep", 1)]
    [InlineData("side", "Sell")]
    [InlineData("durationInMinutes", 61)]
    [InlineData("limitPrice", null)]
    public async Task An_identifier_of_another_order_is_refused_without_showing_it(string field, object? value)
    {
        var (status, body) = await SendAsync(HttpMethod.Put, OrderPath, Request((field, value)));

        status.ShouldBe(HttpStatusCode.Conflict);
        body.TryGetProperty("state", out _).ShouldBeFalse();
    }

    [Theory]
    [InlineData("option", null)]
    [InlineData("side", null)]
    [InlineData("durationInMinutes", 0)]
    [InlineData("durationInMinutes", 10_081)]
    [InlineData("limitPrice", 0)]
    public async Task Terms_that_describe_no_order_never_reach_the_desk(string field, object? value)
    {
        var (status, problem) = await SendAsync(HttpMethod.Put, OrderPath, Request((field, value)));

        status.ShouldBe(HttpStatusCode.BadRequest);
        problem.GetProperty("errors").GetProperty(field).GetArrayLength().ShouldBe(1);
        await order.DidNotReceive().StartAsync(Arg.Any<ParentOrderTerms>());
    }

    [Theory]
    [InlineData(1)]
    [InlineData(10_080)]
    public async Task An_order_lasts_from_a_minute_to_a_week(int minutes)
    {
        order.StartAsync(Arg.Any<ParentOrderTerms>()).Returns(call => ViewOf(call.Arg<ParentOrderTerms>()));

        (await SendAsync(HttpMethod.Put, OrderPath, Request(("durationInMinutes", minutes)))).Status.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task An_order_the_desk_refuses_tells_why_and_is_not_an_order()
    {
        order.StartAsync(Arg.Any<ParentOrderTerms>()).Returns(ViewOf(Started, "QuantityBelowItsStep"));
        order.DescribeAsync().Returns(ViewOf(Started, "QuantityBelowItsStep"));

        var (status, body) = await SendAsync(HttpMethod.Put, OrderPath, Request());

        (status, body.GetProperty("detail").GetString()).ShouldBe((HttpStatusCode.Conflict, "QuantityBelowItsStep"));
        (await SendAsync(HttpMethod.Get, OrderPath)).Status.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task A_client_stops_its_order_and_reads_what_was_done()
    {
        order.StopAsync("ada-trading").Returns(ViewOf(Started) with { State = "Stopped" });

        var (status, body) = await SendAsync(HttpMethod.Delete, OrderPath);

        (status, body.GetProperty("state").GetString(), body.GetProperty("quantityDone").GetDecimal()).ShouldBe((HttpStatusCode.OK, "Stopped", 1.5m));
    }

    [Fact]
    public async Task The_order_of_another_client_and_one_that_never_existed_look_the_same_and_are_left_alone()
    {
        caller = "grace";
        (await SendAsync(HttpMethod.Get, OrderPath)).Status.ShouldBe(HttpStatusCode.NotFound);
        (await SendAsync(HttpMethod.Delete, OrderPath)).Status.ShouldBe(HttpStatusCode.NotFound);
        (await SendAsync(HttpMethod.Put, OrderPath, Request())).Status.ShouldBe(HttpStatusCode.Conflict);

        caller = "ada";
        order.DescribeAsync().Returns(ViewOf(null));
        (await SendAsync(HttpMethod.Get, OrderPath)).Status.ShouldBe(HttpStatusCode.NotFound);
        (await SendAsync(HttpMethod.Delete, OrderPath)).Status.ShouldBe(HttpStatusCode.NotFound);
        await order.DidNotReceiveWithAnyArgs().StopAsync(default!);
    }

    [Fact]
    public async Task A_client_lists_its_own_orders_only()
    {
        var refused = Substitute.For<IClientParentOrderGrain>();
        refused.DescribeAsync().Returns(ViewOf(Started, "DeadlinePassed"));
        var refusedId = Guid.NewGuid();
        grains.GetGrain<IClientParentOrderGrain>(refusedId, Arg.Any<string?>()).Returns(refused);
        var desk = Substitute.For<IQuoteBlotterGrain>();
        grains.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk, Arg.Any<string?>()).Returns(desk);
        desk.DescribeParentOrdersAsync().Returns([new FollowedParentOrder(OrderId, "ada"), new FollowedParentOrder(Guid.NewGuid(), "grace"), new FollowedParentOrder(refusedId, "ada")]);

        var (_, orders) = await SendAsync(HttpMethod.Get, "/v1/parent-orders");

        orders.EnumerateArray().Select(listed => listed.GetProperty("orderId").GetGuid()).ShouldBe([OrderId]);
    }
}
