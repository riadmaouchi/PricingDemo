using System.ComponentModel;
using System.Globalization;

namespace TraderAgent.Adapters.Readings;

public sealed record PositionLine(DateOnly ExpiryDate, decimal Strike, string Right, decimal NetQuantity, decimal AverageOpenPrice, decimal RealizedProfitAndLoss, DateTimeOffset? LastTradedAt);

public sealed record PositionsReading(string UnderlyingSymbol, IReadOnlyList<PositionLine> Largest, int OpenPositions);

public sealed record UnderlyingResultLine(string UnderlyingSymbol, decimal? Result, int OptionsMeasured, int OptionsNotMeasured);

public sealed class PositionReadings(IHttpClientFactory clients, ISignedInTrader trader)
{
    public const string Service = "positions";

    private const int MostPositions = 50;
    private const string Unread = "The positions service does not answer.";

    private static readonly TimeSpan LongestPeriod = TimeSpan.FromDays(31);

    private readonly TraderServices services = new(clients, trader);

    [DisplayName("describe_positions")]
    [Description("The open option positions of the desk on one underlying, largest first, at most 50: net quantity (negative when the desk is short), average open price and realized profit and loss since the position was first opened. openPositions counts them all. Hedges on the underlying are not positions.")]
    public async Task<PositionsReading> DescribePositionsAsync(
        [Description("Underlying symbol, for example BTC or ETH.")] string underlyingSymbol,
        CancellationToken cancellationToken)
    {
        var underlying = DeskReadings.SymbolOf(underlyingSymbol);
        var positions = await services.ReadAsync<IReadOnlyList<PositionLine>>(Service, $"/v1/positions?underlyingSymbol={Uri.EscapeDataString(underlying)}", Unread, cancellationToken);
        PositionLine[] open = [.. positions.Where(position => position.NetQuantity != 0).OrderByDescending(position => Math.Abs(position.NetQuantity))];
        return new PositionsReading(underlying, [.. open.Take(MostPositions)], open.Length);
    }

    [DisplayName("describe_desk_result")]
    [Description("What the options of the desk earned over a period, per underlying, in dollars: their value at its end less their value at its start and the premiums paid, at the recorded mids of the venues. Hedges and fees are left out. A null result, or optionsNotMeasured above 0, means that no price was recorded for those options: their part is unknown, not zero.")]
    public async Task<IReadOnlyList<UnderlyingResultLine>> DescribeDeskResultAsync(
        [Description("Start of the period, UTC, formatted yyyy-MM-ddTHH:mm:ssZ.")] string from,
        [Description("End of the period, UTC, formatted yyyy-MM-ddTHH:mm:ssZ, at most 31 days after its start.")] string to,
        CancellationToken cancellationToken)
    {
        var (start, end) = (InstantOf(from), InstantOf(to));
        return end <= start || end - start > LongestPeriod
            ? throw new ReadingUnavailableException("The period must end after its start, at most 31 days later.")
            : await services.ReadAsync<IReadOnlyList<UnderlyingResultLine>>(Service, $"/v1/positions/result?from={Written(start)}&to={Written(end)}", Unread, cancellationToken);
    }

    private static string Written(DateTimeOffset instant) => Uri.EscapeDataString(instant.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture));

    private static DateTimeOffset InstantOf(string instant) =>
        DateTimeOffset.TryParseExact(instant, "yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed)
            ? parsed
            : throw new ReadingUnavailableException("The instants must be formatted as yyyy-MM-ddTHH:mm:ssZ.");
}
