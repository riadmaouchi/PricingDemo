using System.Globalization;
using System.Runtime.CompilerServices;
using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Quoting.Contracts;

namespace Gateway.ClientApi;

public static class ClientQuoteRequests
{
    public static void MapClientQuoteRequestEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var requests = endpoints.MapGroup("/quote-requests/{requestId:guid}").WithTags("Quote requests");
        requests.MapPut("/", AskAsync)
            .WithName("askForPrice")
            .WithSummary("Ask for an executable price under an identifier the client chooses; sending the same request again returns it instead of opening another.")
            .ProducesProblem(StatusCodes.Status409Conflict);
        requests.MapGet("/", DescribeAsync)
            .WithName("getQuoteRequest")
            .WithSummary("Read a request: its status, its latest price and its trade.")
            .ProducesProblem(StatusCodes.Status404NotFound);
        requests.MapGet("/prices", FollowAsync)
            .WithName("followPrices")
            .WithSummary("Follow a request as server-sent events, one event for each change, until it ends or the access token expires.")
            .Produces<ClientQuoteRequest>(StatusCodes.Status200OK, "text/event-stream")
            .ProducesProblem(StatusCodes.Status404NotFound);
        requests.MapPost("/acceptance", AcceptAsync)
            .WithName("acceptPrice")
            .WithSummary("Trade the price seen. The desk trades at that price or a better one, or refuses.")
            .ProducesProblem(StatusCodes.Status404NotFound);
        requests.MapDelete("/", CancelAsync)
            .WithName("cancelQuoteRequest")
            .WithSummary("Cancel a request.")
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    private static async Task<Results<Ok<ClientQuoteRequest>, ValidationProblem, ProblemHttpResult>> AskAsync(
        Guid requestId,
        QuoteRequestTerms terms,
        ClaimsPrincipal caller,
        [FromServices] IGrainFactory grains)
    {
        if (terms.Option is not { UnderlyingSymbol.Length: > 0 } option)
        {
            return Invalid("option", "The option is described as listed in its chain.");
        }

        if (terms.Quantity <= 0)
        {
            return Invalid("quantity", "The quantity is above zero.");
        }

        var request = new StreamRequest(
            ClientIdOf(caller),
            option.OptionId,
            option.UnderlyingSymbol.Trim().ToUpperInvariant(),
            option.ExpiryDate,
            option.Strike,
            option.Right.ToString(),
            terms.Quantity,
            ClientName: ClientNameOf(caller),
            HedgesDelta: terms.HedgesDelta);
        try
        {
            var view = await grains.GetGrain<IQuoteStreamGrain>(requestId).OpenAsync(request);
            return IsTheSameRequest(view, request)
                ? TypedResults.Ok(RequestOf(view))
                : TypedResults.Problem("This identifier already names another request.", statusCode: StatusCodes.Status409Conflict);
        }
        catch (QuoteRequestRefusedException refusal)
        {
            return TypedResults.Problem(refusal.Message, statusCode: StatusCodes.Status409Conflict, title: "Request refused");
        }
        catch (ArgumentException exception)
        {
            return Invalid("option", exception.Message);
        }
    }

    private static async Task<Results<Ok<ClientQuoteRequest>, ProblemHttpResult>> DescribeAsync(Guid requestId, ClaimsPrincipal caller, [FromServices] IGrainFactory grains) =>
        await RequestedByAsync(caller, grains.GetGrain<IQuoteStreamGrain>(requestId)) is { } view ? TypedResults.Ok(RequestOf(view)) : NotFound();

    private static async Task<Results<ServerSentEventsResult<ClientQuoteRequest>, ProblemHttpResult>> FollowAsync(
        Guid requestId,
        ClaimsPrincipal caller,
        [FromServices] IGrainFactory grains,
        [FromServices] TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        var stream = grains.GetGrain<IQuoteStreamGrain>(requestId);
        return await RequestedByAsync(caller, stream) is null
            ? NotFound()
            : TypedResults.ServerSentEvents(PricesUntilAsync(stream, TokenExpiryOf(caller) - timeProvider.GetUtcNow(), timeProvider, cancellationToken), eventType: "price");
    }

    private static async Task<Results<Ok<AcceptanceAnswer>, ValidationProblem, ProblemHttpResult>> AcceptAsync(
        Guid requestId,
        PriceAcceptance acceptance,
        ClaimsPrincipal caller,
        [FromServices] IGrainFactory grains)
    {
        if (acceptance is not { Side: { } side, Price: { } price })
        {
            return Invalid("price", "The side and the price seen are required.");
        }

        var stream = grains.GetGrain<IQuoteStreamGrain>(requestId);
        if (await RequestedByAsync(caller, stream) is null)
        {
            return NotFound();
        }

        var outcome = acceptance.Quantity is { } quantity
            ? await stream.AcceptPartAsync(acceptance.PriceVersion, side.ToString(), price, quantity)
            : await stream.AcceptAsync(acceptance.PriceVersion, side.ToString(), price);
        return TypedResults.Ok(new AcceptanceAnswer(outcome.IsAccepted, outcome.TradeId, outcome.Price, outcome.Rejection, outcome.AcceptableQuantity));
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> CancelAsync(Guid requestId, ClaimsPrincipal caller, [FromServices] IGrainFactory grains)
    {
        var stream = grains.GetGrain<IQuoteStreamGrain>(requestId);
        if (await RequestedByAsync(caller, stream) is null)
        {
            return NotFound();
        }

        await stream.CancelAsync();
        return TypedResults.NoContent();
    }

    private static async Task<QuoteStreamView?> RequestedByAsync(ClaimsPrincipal caller, IQuoteStreamGrain stream)
    {
        try
        {
            var view = await stream.DescribeAsync();
            return view.ClientId == ClientIdOf(caller) ? view : null;
        }
        catch (QuoteStreamUnavailableException)
        {
            return null;
        }
    }

    private static async IAsyncEnumerable<ClientQuoteRequest> PricesUntilAsync(
        IQuoteStreamGrain stream,
        TimeSpan tokenLifetime,
        TimeProvider timeProvider,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        if (tokenLifetime <= TimeSpan.Zero)
        {
            yield break;
        }

        using var tokenExpiry = new CancellationTokenSource(tokenLifetime, timeProvider);
        using var ending = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, tokenExpiry.Token);
        await using var prices = stream.WatchAsync(ending.Token).GetAsyncEnumerator(ending.Token);
        while (await HasAnotherAsync(prices, ending.Token))
        {
            yield return RequestOf(prices.Current);
        }
    }

    private static async Task<bool> HasAnotherAsync(IAsyncEnumerator<QuoteStreamView> prices, CancellationToken ending)
    {
        try
        {
            return await prices.MoveNextAsync();
        }
        catch (OperationCanceledException) when (ending.IsCancellationRequested)
        {
            return false;
        }
    }

    private static DateTimeOffset TokenExpiryOf(ClaimsPrincipal caller) =>
        long.TryParse(caller.FindFirst("exp")?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds)
            ? DateTimeOffset.FromUnixTimeSeconds(seconds)
            : DateTimeOffset.MinValue;

    private static bool IsTheSameRequest(QuoteStreamView view, StreamRequest request) =>
        view.ClientId == request.ClientId && view.OptionId == request.OptionId && view.Quantity == request.Quantity && view.HedgesDelta == request.HedgesDelta;

    private static ClientQuoteRequest RequestOf(QuoteStreamView view) =>
        new(
            view.RequestId,
            new TradableOption(view.OptionId, view.UnderlyingSymbol, view.ExpiryDate, view.Strike, Enum.Parse<OptionRight>(view.Right)),
            view.Quantity,
            view.HedgesDelta,
            view.Status,
            new ExecutablePrice(view.QuoteVersion, view.Bid, view.Ask, view.ValidUntil),
            view.ExpiresAt,
            view is { TradeSide: { } side, TradePrice: { } price } ? new ClientTrade(side, price) : null,
            view.RejectionReason);

    private static string ClientIdOf(ClaimsPrincipal caller) => caller.FindFirst("sub")!.Value;

    private static string? ClientNameOf(ClaimsPrincipal caller) => caller.FindFirst("name")?.Value ?? caller.FindFirst("preferred_username")?.Value;

    private static ProblemHttpResult NotFound() => TypedResults.Problem("This client made no such request.", statusCode: StatusCodes.Status404NotFound);

    private static ValidationProblem Invalid(string field, string reason) => TypedResults.ValidationProblem(new Dictionary<string, string[]> { [field] = [reason] });
}
