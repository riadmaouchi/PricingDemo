using System.Globalization;
using System.Runtime.CompilerServices;
using Gateway.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Quoting.Contracts;

namespace Gateway.QuoteRequests;

[Authorize]
public sealed class QuoteRequestHub(IGrainFactory grainFactory) : Hub
{
    private const string ExpiryDateFormat = "yyyy-MM-dd";

    public const string Path = "/hubs/quote-requests";

    private string DecidedBy =>
        Context.User?.FindFirst("preferred_username")?.Value is { Length: > 0 } username ? username : ClientId;

    private string ClientId =>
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
        string quantity)
    {
        if (!DateOnly.TryParseExact(expiryDate, ExpiryDateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedExpiryDate))
        {
            throw new HubException("Expiry date must be formatted as yyyy-MM-dd.");
        }

        if (right is not ("Call" or "Put"))
        {
            throw new HubException("Right must be Call or Put.");
        }

        var request = new StreamRequest(ClientId, optionId, underlyingSymbol, parsedExpiryDate, AmountOf(strike), right, AmountOf(quantity));
        return (await Translated(() => StreamOf(Guid.CreateVersion7()).OpenAsync(request))).ToClientMessage();
    }

    [Authorize(Policy = DeskRoles.ClientPolicy)]
    public async Task<QuoteStreamMessage> RequestStrategy(
        string strategyName,
        string underlyingSymbol,
        string expiryDate,
        StrategyLegMessage[] legs,
        string quantity)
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
            [.. legs.Select(leg => new StrategyLegRequest(leg.OptionId, AmountOf(leg.Strike), leg.Right, leg.Ratio, leg.Direction, leg.ExpiryDate is { } legExpiry ? ExpiryDateOf(legExpiry) : null))]);
        return (await Translated(() => StreamOf(Guid.CreateVersion7()).OpenAsync(request))).ToClientMessage();
    }

    [Authorize(Policy = DeskRoles.ClientPolicy)]
    public async IAsyncEnumerable<QuoteStreamMessage> WatchStream(Guid requestId, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await RequestedByCallerAsync(requestId);
        await foreach (var view in StreamOf(requestId).WatchAsync(cancellationToken))
        {
            yield return view.ToClientMessage();
        }
    }

    [Authorize(Policy = DeskRoles.ClientPolicy)]
    public async Task<QuoteAcceptanceMessage> Accept(Guid requestId, long quoteVersion, string side, string? seenPrice)
    {
        var seen = OptionalAmountOf(seenPrice);
        await RequestedByCallerAsync(requestId);
        return (await Translated(() => StreamOf(requestId).AcceptAsync(quoteVersion, side, seen))).ToMessage();
    }

    [Authorize(Policy = DeskRoles.ClientPolicy)]
    public async Task Cancel(Guid requestId)
    {
        await RequestedByCallerAsync(requestId);
        await Translated(() => StreamOf(requestId).CancelAsync());
    }

    [Authorize(Policy = DeskRoles.TraderPolicy)]
    public async IAsyncEnumerable<QuoteStreamMessage[]> WatchBlotter([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (var views in grainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk).WatchAsync(cancellationToken))
        {
            yield return [.. views.Select(QuoteStreamMessages.ToDeskMessage)];
        }
    }

    [Authorize(Policy = DeskRoles.TraderPolicy)]
    public Task AdjustAutomaticPricing(Guid requestId, int halfSpreadInTicks, int skewInTicks) =>
        Translated(() => StreamOf(requestId).AdjustAutomaticPricingAsync(halfSpreadInTicks, skewInTicks, DecidedBy));

    [Authorize(Policy = DeskRoles.TraderPolicy)]
    public Task ShiftVolatility(Guid requestId, double volatilityPoints) =>
        Translated(() => StreamOf(requestId).ShiftVolatilityAsync(volatilityPoints, DecidedBy));

    [Authorize(Policy = DeskRoles.TraderPolicy)]
    public Task PriceManually(Guid requestId, string? bid, string? ask)
    {
        var manualBid = OptionalAmountOf(bid);
        var manualAsk = OptionalAmountOf(ask);
        var decidedBy = DecidedBy;
        return Translated(() => StreamOf(requestId).PriceManuallyAsync(manualBid, manualAsk, decidedBy));
    }

    [Authorize(Policy = DeskRoles.TraderPolicy)]
    public Task Pull(Guid requestId) => Translated(() => StreamOf(requestId).PullAsync(DecidedBy));

    [Authorize(Policy = DeskRoles.TraderPolicy)]
    public Task Resume(Guid requestId) => Translated(() => StreamOf(requestId).ResumeAsync(DecidedBy));

    [Authorize(Policy = DeskRoles.TraderPolicy)]
    public Task Reject(Guid requestId, string reason) => Translated(() => StreamOf(requestId).RejectAsync(reason, DecidedBy));

    [Authorize(Policy = DeskRoles.TraderPolicy)]
    public Task<int> HaltQuoting(string reason) => Translated(() => Desk.HaltQuotingAsync(reason, DecidedBy));

    [Authorize(Policy = DeskRoles.TraderPolicy)]
    public Task ResumeQuoting() => Translated(() => Desk.ResumeQuotingAsync(DecidedBy));

    [Authorize(Policy = DeskRoles.TraderPolicy)]
    public async Task<DeskQuotingMessage> DescribeDesk() => DeskQuotingMessage.Of(await Desk.DescribeDeskAsync());

    private IQuoteBlotterGrain Desk => grainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk);

    private static decimal AmountOf(string text) =>
        QuoteStreamMessages.TryParseAmount(text, out var amount)
            ? amount
            : throw new HubException($"{text} is not an amount written with a decimal point.");

    private static decimal? OptionalAmountOf(string? text) => string.IsNullOrWhiteSpace(text) ? null : AmountOf(text);

    private IQuoteStreamGrain StreamOf(Guid requestId) => grainFactory.GetGrain<IQuoteStreamGrain>(requestId);

    private async Task RequestedByCallerAsync(Guid requestId)
    {
        var view = await Translated(() => StreamOf(requestId).DescribeAsync());
        if (view.ClientId != ClientId)
        {
            throw new HubException("This stream was requested by another client.");
        }
    }

    private static async Task Translated(Func<Task> call) =>
        await Translated(async () =>
        {
            await call();
            return true;
        });

    private static async Task<T> Translated<T>(Func<Task<T>> call)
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
