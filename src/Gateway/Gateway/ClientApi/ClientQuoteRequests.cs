using System.Globalization;
using System.Runtime.CompilerServices;
using System.Security.Claims;
using Gateway.QuoteRequests;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Quoting.Contracts;

namespace Gateway.ClientApi;

public static class ClientQuoteRequests
{
    private const int MostLegs = 4;

    public static void MapClientQuoteRequestEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var requests = endpoints.MapGroup("/quote-requests/{requestId:guid}").WithTags("Quote requests");
        requests.MapPut("/", AskAsync)
            .WithName("askForPrice")
            .WithSummary("Ask for an executable price on one option, or on a package of 2 to 4 options priced as one, under an identifier the client chooses; sending the same request again returns it instead of opening another.")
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
        PackageLegTerms?[] legs = terms.Legs ?? [];
        if (legs.Length == 0 && !terms.Option.IsNamed())
        {
            return ClientCaller.Invalid("option", "The option is described as listed in its chain.");
        }

        if (legs.Length > 0 && ReasonAgainst(legs, terms.Option) is { } reason)
        {
            return ClientCaller.Invalid("legs", reason);
        }

        if (terms.Quantity <= 0)
        {
            return ClientCaller.Invalid("quantity", "The quantity is above zero.");
        }

        var option = terms.Option ?? legs[0]!.Option!;
        var request = new StreamRequest(
            caller.ClientId(),
            option.OptionId,
            option.UnderlyingSymbol.Trim().ToUpperInvariant(),
            option.ExpiryDate,
            option.Strike,
            option.Right.ToString(),
            terms.Quantity,
            Legs: legs.Length == 0 ? null : [.. legs.Select(leg => LegOf(leg!))],
            ClientName: caller.ClientName(),
            HedgesDelta: terms.HedgesDelta);
        try
        {
            var view = await grains.GetGrain<IQuoteStreamGrain>(requestId).OpenDespiteAnInterruptionAsync(request);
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
            return ClientCaller.Invalid(legs.Length == 0 ? "option" : "legs", exception.Message);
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
        [FromServices] IGrainFactory grains,
        [FromServices] TimeProvider timeProvider)
    {
        if (acceptance is not { Side: { } side, Price: { } price })
        {
            return ClientCaller.Invalid("price", "The side and the price seen are required.");
        }

        var stream = grains.GetGrain<IQuoteStreamGrain>(requestId);
        if (await RequestedByAsync(caller, stream) is null)
        {
            return NotFound();
        }

        var accepting = acceptance.Quantity is { } quantity
            ? stream.AcceptPartAsync(acceptance.PriceVersion, side.ToString(), price, quantity)
            : stream.AcceptAsync(acceptance.PriceVersion, side.ToString(), price);
        var outcome = await accepting.ConfirmedByAsync(stream, timeProvider);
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
            return view.ClientId == caller.ClientId() ? view : null;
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
        view.ClientId == request.ClientId && view.OptionId == request.OptionId && view.Quantity == request.Quantity && view.HedgesDelta == request.HedgesDelta
        && PackageLegsOf(view).SequenceEqual(request.Legs ?? []);

    private static StrategyLegRequest[] PackageLegsOf(QuoteStreamView view) => view.Legs.Length > 1 ? view.Legs : [];

    private static StrategyLegRequest LegOf(PackageLegTerms leg) =>
        new(leg.Option!.OptionId, leg.Option.Strike, leg.Option.Right.ToString(), leg.Ratio, leg.Side!.Value.ToString(), leg.Option.ExpiryDate);

    private static string? ReasonAgainst(PackageLegTerms?[] legs, TradableOption? option)
    {
        if (option is not null)
        {
            return "A request names one option or the legs of a package, not both.";
        }

        if (legs.Length is < 2 or > MostLegs)
        {
            return $"A package has between 2 and {MostLegs} legs.";
        }

        if (legs.Any(leg => leg is not { Side: not null } || !leg.Option.IsNamed()))
        {
            return "Each leg has a side and an option described as listed in its chain.";
        }

        return legs.Select(leg => leg!.Option!.UnderlyingSymbol.Trim().ToUpperInvariant()).Distinct(StringComparer.Ordinal).Count() == 1
            ? null
            : "Every leg of a package is on the same underlying.";
    }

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
            view.RejectionReason,
            [.. PackageLegsOf(view).Select(leg => new PackageLeg(
                new TradableOption(leg.OptionId, view.UnderlyingSymbol, leg.ExpiryDate ?? view.ExpiryDate, leg.Strike, Enum.Parse<OptionRight>(leg.Right)),
                leg.Direction,
                leg.Ratio))]);

    private static ProblemHttpResult NotFound() => TypedResults.Problem("This client made no such request.", statusCode: StatusCodes.Status404NotFound);
}
