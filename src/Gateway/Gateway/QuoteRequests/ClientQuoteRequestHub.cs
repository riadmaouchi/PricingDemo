using System.Globalization;
using System.Runtime.CompilerServices;
using Gateway.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;
using Quoting.Contracts;

namespace Gateway.QuoteRequests;

[Authorize]
public class ClientQuoteRequestHub(IGrainFactory grainFactory, IOptions<ClientSiteOptions> clientSite, TimeProvider timeProvider) : Hub
{
    public const int LongestParentOrderInMinutes = 7 * 24 * 60;

    private const string ExpiryDateFormat = "yyyy-MM-dd";

    public const string Path = "/hubs/quote-requests";

    protected string DecidedBy =>
        Context.User?.FindFirst("preferred_username")?.Value is { Length: > 0 } username ? username : ClientId;

    protected string? ClientName =>
        Context.User?.FindFirst("name")?.Value is { Length: > 0 } name ? name : Context.User?.FindFirst("preferred_username")?.Value;

    protected string ClientId =>
        Context.User?.FindFirst("sub")?.Value is { Length: > 0 } subject
            ? subject
            : throw new HubException("The signed-in user has no subject.");

    [Authorize(Policy = DeskRoles.ClientPolicy)]
    public async Task<QuoteStreamMessage> RequestStream(
        Guid optionId,
        string underlyingSymbol,
        string expiryDate,
        string strike,
        string right,
        string quantity,
        bool hedgesDelta)
    {
        if (!DateOnly.TryParseExact(expiryDate, ExpiryDateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedExpiryDate))
        {
            throw new HubException("Expiry date must be formatted as yyyy-MM-dd.");
        }

        if (right is not ("Call" or "Put"))
        {
            throw new HubException("Right must be Call or Put.");
        }

        var request = new StreamRequest(ClientId, optionId, underlyingSymbol, parsedExpiryDate, AmountOf(strike), right, AmountOf(quantity), ClientName: ClientName, HedgesDelta: hedgesDelta);
        return (await Translated(() => StreamOf(Guid.CreateVersion7()).OpenDespiteAnInterruptionAsync(request))).ToClientMessage(clientSite.Value.ShowsVenueQuotes);
    }

    [Authorize(Policy = DeskRoles.ClientPolicy)]
    public async Task<ParentOrderMessage> StartParentOrder(
        Guid optionId,
        string underlyingSymbol,
        string expiryDate,
        string strike,
        string right,
        string side,
        string quantity,
        string quantityStep,
        int durationInMinutes,
        string? limitPrice)
    {
        if (!DateOnly.TryParseExact(expiryDate, ExpiryDateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedExpiryDate))
        {
            throw new HubException("Expiry date must be formatted as yyyy-MM-dd.");
        }

        if (right is not ("Call" or "Put") || side is not ("Buy" or "Sell"))
        {
            throw new HubException("Right must be Call or Put and side Buy or Sell.");
        }

        if (durationInMinutes is < 1 or > LongestParentOrderInMinutes)
        {
            throw new HubException($"The duration must be between 1 and {LongestParentOrderInMinutes} minutes.");
        }

        var startsAt = Now;
        var terms = new ParentOrderTerms(
            ClientId,
            optionId,
            underlyingSymbol.Trim().ToUpperInvariant(),
            parsedExpiryDate,
            AmountOf(strike),
            right,
            side,
            AmountOf(quantity),
            AmountOf(quantityStep),
            startsAt,
            startsAt.AddMinutes(durationInMinutes),
            OptionalAmountOf(limitPrice),
            ClientName);
        return ParentOrderMessage.ForClient(await ParentOrderOf(Guid.CreateVersion7()).StartAsync(terms));
    }

    [Authorize(Policy = DeskRoles.ClientPolicy)]
    public async Task<ParentOrderMessage[]> DescribeParentOrders()
    {
        var clientId = ClientId;
        var followed = await Grains.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk).DescribeParentOrdersAsync();
        var views = await Task.WhenAll(followed.Where(order => order.ClientId == clientId).Select(order => ParentOrderOf(order.OrderId).DescribeAsync()));
        return [.. views.Where(view => view.Terms?.ClientId == clientId).Select(ParentOrderMessage.ForClient)];
    }

    [Authorize(Policy = DeskRoles.ClientPolicy)]
    public async Task<ParentOrderMessage> StopOwnParentOrder(Guid orderId)
    {
        var order = ParentOrderOf(orderId);
        return (await order.DescribeAsync()).Terms?.ClientId == ClientId
            ? ParentOrderMessage.ForClient(await order.StopAsync(DecidedBy))
            : throw new HubException("This client started no such order.");
    }

    [Authorize(Policy = DeskRoles.ClientPolicy)]
    public async Task<QuoteStreamMessage> RequestStrategy(
        string strategyName,
        string underlyingSymbol,
        string expiryDate,
        StrategyLegMessage[] legs,
        string quantity,
        bool hedgesDelta)
    {
        if (!DateOnly.TryParseExact(expiryDate, ExpiryDateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedExpiryDate))
        {
            throw new HubException("Expiry date must be formatted as yyyy-MM-dd.");
        }

        if (legs is not { Length: >= 2 and <= 4 })
        {
            throw new HubException("A strategy has between 2 and 4 legs.");
        }

        if (legs.Any(leg => leg.Right is not ("Call" or "Put") || leg.Direction is not ("Buy" or "Sell")))
        {
            throw new HubException("Each leg is a Call or a Put, bought or sold.");
        }

        if (legs.Any(leg => leg.ExpiryDate is { } legExpiry && !IsExpiryDate(legExpiry)))
        {
            throw new HubException("Leg expiry dates must be formatted as yyyy-MM-dd.");
        }

        var first = legs[0];
        var request = new StreamRequest(
            ClientId,
            first.OptionId,
            underlyingSymbol,
            parsedExpiryDate,
            AmountOf(first.Strike),
            first.Right,
            AmountOf(quantity),
            strategyName,
            [.. legs.Select(leg => new StrategyLegRequest(leg.OptionId, AmountOf(leg.Strike), leg.Right, leg.Ratio, leg.Direction, leg.ExpiryDate is { } legExpiry ? ExpiryDateOf(legExpiry) : null))],
            ClientName,
            hedgesDelta);
        return (await Translated(() => StreamOf(Guid.CreateVersion7()).OpenDespiteAnInterruptionAsync(request))).ToClientMessage(clientSite.Value.ShowsVenueQuotes);
    }

    [Authorize(Policy = DeskRoles.ClientPolicy)]
    public async IAsyncEnumerable<QuoteStreamMessage> WatchStream(Guid requestId, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await RequestedByCallerAsync(requestId);
        await foreach (var view in StreamOf(requestId).WatchAsync(cancellationToken))
        {
            yield return view.ToClientMessage(clientSite.Value.ShowsVenueQuotes);
        }
    }

    [Authorize(Policy = DeskRoles.ClientPolicy)]
    public async Task<QuoteAcceptanceMessage> Accept(Guid requestId, long quoteVersion, string side, string? seenPrice)
    {
        var seen = OptionalAmountOf(seenPrice);
        await RequestedByCallerAsync(requestId);
        return (await Translated(() => StreamOf(requestId).AcceptAsync(quoteVersion, side, seen).ConfirmedByAsync(StreamOf(requestId), timeProvider))).ToMessage();
    }

    [Authorize(Policy = DeskRoles.ClientPolicy)]
    public async Task<QuoteAcceptanceMessage> AcceptPart(Guid requestId, long quoteVersion, string side, string? seenPrice, string quantity)
    {
        var seen = OptionalAmountOf(seenPrice);
        if (!QuoteStreamMessages.TryParseAmount(quantity, out var part))
        {
            throw new HubException("The quantity must be a decimal number.");
        }

        await RequestedByCallerAsync(requestId);
        return (await Translated(() => StreamOf(requestId).AcceptPartAsync(quoteVersion, side, seen, part).ConfirmedByAsync(StreamOf(requestId), timeProvider))).ToMessage();
    }

    [Authorize(Policy = DeskRoles.ClientPolicy)]
    public async Task Cancel(Guid requestId)
    {
        await RequestedByCallerAsync(requestId);
        await Translated(() => StreamOf(requestId).CancelAsync());
    }


    protected static decimal AmountOf(string text) =>
        QuoteStreamMessages.TryParseAmount(text, out var amount)
            ? amount
            : throw new HubException($"{text} is not an amount written with a decimal point.");

    protected static decimal? OptionalAmountOf(string? text) => string.IsNullOrWhiteSpace(text) ? null : AmountOf(text);

    protected IGrainFactory Grains => grainFactory;

    protected DateTimeOffset Now => timeProvider.GetUtcNow();

    protected IClientParentOrderGrain ParentOrderOf(Guid orderId) => grainFactory.GetGrain<IClientParentOrderGrain>(orderId);

    protected IQuoteStreamGrain StreamOf(Guid requestId) => grainFactory.GetGrain<IQuoteStreamGrain>(requestId);

    private async Task RequestedByCallerAsync(Guid requestId)
    {
        var view = await Translated(() => StreamOf(requestId).DescribeAsync());
        if (view.ClientId != ClientId)
        {
            throw new HubException("This stream was requested by another client.");
        }
    }

    protected static async Task Translated(Func<Task> call) =>
        await Translated(async () =>
        {
            await call();
            return true;
        });

    protected static async Task<T> Translated<T>(Func<Task<T>> call)
    {
        try
        {
            return await call();
        }
        catch (QuoteStreamUnavailableException)
        {
            throw new HubException("This stream does not exist.");
        }
        catch (QuoteRequestRefusedException refusal)
        {
            throw new HubException($"Refused: {refusal.Message}");
        }
        catch (ArgumentException exception)
        {
            throw new HubException(exception.Message);
        }
    }

    private static bool IsExpiryDate(string text) =>
        DateOnly.TryParseExact(text, ExpiryDateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out _);

    private static DateOnly ExpiryDateOf(string text) =>
        DateOnly.ParseExact(text, ExpiryDateFormat, CultureInfo.InvariantCulture);
}
