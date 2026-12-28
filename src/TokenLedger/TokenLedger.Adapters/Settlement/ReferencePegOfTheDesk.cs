using Microsoft.Extensions.Logging;
using Pricing.Contracts;
using TokenLedger.UseCases;

namespace TokenLedger.Adapters.Settlement;

public sealed partial class ReferencePegOfTheDesk(IGrainFactory grains, TimeProvider timeProvider, ILogger<ReferencePegOfTheDesk> logger) : IReferencePeg
{
    public static readonly TimeSpan ReadingTimeout = TimeSpan.FromSeconds(5);

    public async Task<PegStatus> ReadAsync(CancellationToken cancellationToken)
    {
        try
        {
            var pegs = await grains.GetGrain<IStablecoinPegsGrain>(IStablecoinPegsGrain.Key).DescribePegsAsync().WaitAsync(ReadingTimeout, timeProvider, cancellationToken);
            return pegs.FirstOrDefault(peg => peg.Token == IReferencePeg.Token) is { } reading && Enum.TryParse<PegStatus>(reading.Status, out var status) ? status : PegStatus.Unknown;
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            LogPegNotRead(exception);
            return PegStatus.Unknown;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The peg of the reference stablecoin could not be read, trades are settled without it")]
    private partial void LogPegNotRead(Exception exception);
}

public sealed class NoReferencePeg : IReferencePeg
{
    public Task<PegStatus> ReadAsync(CancellationToken cancellationToken) => Task.FromResult(PegStatus.Unknown);
}
