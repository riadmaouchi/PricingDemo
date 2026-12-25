namespace Pricing.Contracts;

public interface IRecordedChainReplay
{
    Task<IEnumerable<OptionChainTheoreticalValuesUpdate>?> ReplayAsync(string underlyingSymbol, DateOnly expiryDate, DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken);
}
