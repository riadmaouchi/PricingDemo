using System.Security.Claims;
using Gateway.QuoteRequests;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Quoting.Contracts;

namespace Gateway.ClientApi;

public static class ClientParentOrders
{
    public static void MapClientParentOrderEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var orders = endpoints.MapGroup("/parent-orders").WithTags("Parent orders");
        orders.MapGet("/", ListAsync)
            .WithName("listParentOrders")
            .WithSummary("Read the parent orders of the client that the desk still follows, the finished ones included for a while.");
        orders.MapPut("/{orderId:guid}", StartAsync)
            .WithName("startParentOrder")
            .WithSummary("Have the desk trade a quantity of one option over a duration, under an identifier the client chooses; sending the same order again returns it instead of starting another.")
            .ProducesProblem(StatusCodes.Status409Conflict);
        orders.MapGet("/{orderId:guid}", DescribeAsync)
            .WithName("getParentOrder")
            .WithSummary("Read a parent order: its state, the quantity done, its average price and its trades.")
            .ProducesProblem(StatusCodes.Status404NotFound);
        orders.MapDelete("/{orderId:guid}", StopAsync)
            .WithName("stopParentOrder")
            .WithSummary("Stop a parent order. What is done stays done; the answer tells how much.")
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    private static async Task<Ok<ClientParentOrder[]>> ListAsync(ClaimsPrincipal caller, [FromServices] IGrainFactory grains)
    {
        var clientId = caller.ClientId();
        var followed = await grains.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk).DescribeParentOrdersAsync();
        var views = await Task.WhenAll(followed.Where(order => order.ClientId == clientId).Select(order => grains.GetGrain<IClientParentOrderGrain>(order.OrderId).DescribeAsync()));
        return TypedResults.Ok(views.Where(view => view is { Refusal: null, Terms: { } terms } && terms.ClientId == clientId).Select(view => OrderOf(view, view.Terms!)).ToArray());
    }

    private static async Task<Results<Ok<ClientParentOrder>, ValidationProblem, ProblemHttpResult>> StartAsync(
        Guid orderId,
        ParentOrderRequest request,
        ClaimsPrincipal caller,
        [FromServices] IGrainFactory grains,
        [FromServices] TimeProvider timeProvider)
    {
        if (request.Option is not { UnderlyingSymbol.Length: > 0 } option)
        {
            return ClientCaller.Invalid("option", "The option is described as listed in its chain.");
        }

        if (request.Side is not { } side)
        {
            return ClientCaller.Invalid("side", "The side is Buy or Sell.");
        }

        if (request.DurationInMinutes is < 1 or > ClientQuoteRequestHub.LongestParentOrderInMinutes)
        {
            return ClientCaller.Invalid("durationInMinutes", $"The duration is between 1 and {ClientQuoteRequestHub.LongestParentOrderInMinutes} minutes.");
        }

        if (request.LimitPrice is <= 0m)
        {
            return ClientCaller.Invalid("limitPrice", "The limit price is above zero.");
        }

        var startsAt = timeProvider.GetUtcNow();
        var terms = new ParentOrderTerms(
            caller.ClientId(),
            option.OptionId,
            option.UnderlyingSymbol.Trim().ToUpperInvariant(),
            option.ExpiryDate,
            option.Strike,
            option.Right.ToString(),
            side.ToString(),
            request.Quantity,
            request.QuantityStep,
            startsAt,
            startsAt.AddMinutes(request.DurationInMinutes),
            request.LimitPrice,
            caller.ClientName());
        var view = await grains.GetGrain<IClientParentOrderGrain>(orderId).StartAsync(terms);
        if (view.Terms is not { } started || !IsTheSameOrder(started, terms))
        {
            return TypedResults.Problem("This identifier already names another order.", statusCode: StatusCodes.Status409Conflict);
        }

        return view.Refusal is { } refusal
            ? TypedResults.Problem(refusal, statusCode: StatusCodes.Status409Conflict, title: "Order refused")
            : TypedResults.Ok(OrderOf(view, started));
    }

    private static async Task<Results<Ok<ClientParentOrder>, ProblemHttpResult>> DescribeAsync(Guid orderId, ClaimsPrincipal caller, [FromServices] IGrainFactory grains) =>
        AnswerOf(await StartedByAsync(caller, grains.GetGrain<IClientParentOrderGrain>(orderId)));

    private static async Task<Results<Ok<ClientParentOrder>, ProblemHttpResult>> StopAsync(Guid orderId, ClaimsPrincipal caller, [FromServices] IGrainFactory grains)
    {
        var order = grains.GetGrain<IClientParentOrderGrain>(orderId);
        return await StartedByAsync(caller, order) is null
            ? AnswerOf(null)
            : AnswerOf(await order.StopAsync(caller.ClientName() ?? caller.ClientId()));
    }

    private static async Task<ParentOrderView?> StartedByAsync(ClaimsPrincipal caller, IClientParentOrderGrain order)
    {
        var view = await order.DescribeAsync();
        return view.Refusal is null && view.Terms?.ClientId == caller.ClientId() ? view : null;
    }

    private static Results<Ok<ClientParentOrder>, ProblemHttpResult> AnswerOf(ParentOrderView? view) =>
        view?.Terms is { } terms
            ? TypedResults.Ok(OrderOf(view, terms))
            : TypedResults.Problem("This client started no such order.", statusCode: StatusCodes.Status404NotFound);

    private static bool IsTheSameOrder(ParentOrderTerms started, ParentOrderTerms asked) =>
        started with { StartsAt = asked.StartsAt, EndsAt = asked.StartsAt + (started.EndsAt - started.StartsAt), ClientName = asked.ClientName } == asked;

    private static ClientParentOrder OrderOf(ParentOrderView view, ParentOrderTerms terms) =>
        new(
            view.OrderId,
            new TradableOption(terms.OptionId, terms.UnderlyingSymbol, terms.ExpiryDate, terms.Strike, Enum.Parse<OptionRight>(terms.Right)),
            Enum.Parse<ClientSide>(terms.Side),
            terms.Quantity,
            terms.QuantityStep,
            terms.LimitPrice,
            terms.StartsAt,
            terms.EndsAt,
            view.State,
            view.QuantityDone,
            view.AveragePrice,
            [.. view.Trades.Select(trade => new ParentOrderTrade(trade.RequestId, trade.Quantity, trade.Price, trade.At))]);
}
