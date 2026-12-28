using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Quoting.Entities;
using Quoting.UseCases;

namespace Quoting.Adapters.OrderBooks;

public sealed partial class PublicVenueOrderBooks(
    IHttpClientFactory httpClients,
    IOptions<HedgeOrderBooksOptions> options,
    TimeProvider timeProvider,
    ILogger<PublicVenueOrderBooks> logger) : IVenueOrderBooks
{
    public const string HttpClientName = "venue-order-books";

    public async Task<IReadOnlyList<VenueOrderBook>> ReadAsync(string underlyingSymbol, string? venue = null)
    {
        var symbol = underlyingSymbol.Trim().ToUpperInvariant();
        if (!options.Value.Enabled || symbol.Length == 0 || !symbol.All(char.IsAsciiLetterOrDigit))
        {
            return [];
        }

        using var timeout = new CancellationTokenSource(options.Value.ReadTimeout, timeProvider);
        var deadline = timeout.Token;
        var books = await Task.WhenAll(PublicOrderBook.All.Where(book => venue is null || book.Venue == venue).Select(book => ReadAsync(book, symbol, deadline)));
        return [.. books.OfType<VenueOrderBook>()];
    }

    private async Task<VenueOrderBook?> ReadAsync(PublicOrderBook book, string symbol, CancellationToken cancellationToken)
    {
        try
        {
            using var client = httpClients.CreateClient(HttpClientName);
            await using var stream = await client.GetStreamAsync(book.AddressOf(symbol), cancellationToken);
            using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
            return book.Read(document.RootElement, options.Value.TakerFees[book.Venue]);
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException or OperationCanceledException or InvalidOperationException or KeyNotFoundException or FormatException or OverflowException or IndexOutOfRangeException)
        {
            LogUnreadable(book.Venue, symbol, exception.Message);
            return null;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Order book of {Underlying} on {Venue} could not be read: {Reason}")]
    private partial void LogUnreadable(string venue, string underlying, string reason);
}
