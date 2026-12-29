using TokenLedger.Entities;

namespace TokenLedger.UseCases;

public sealed record TokenNetwork(string Name, long ChainId, string Contract, string Genesis)
{
    public string Key => $"{ChainId}:{Genesis}:{Contract}";
}

public sealed class TokenNetworkUnavailableException(string message, Exception? innerException = null) : Exception(message, innerException);

public interface ITokenNetwork
{
    Task<TokenNetwork?> FindAsync(CancellationToken cancellationToken);

    Task<TokenNetwork> OpenAsync(CancellationToken cancellationToken);

    Task<string> RecordAsync(TokenNetwork network, IReadOnlyList<TokenMovement> movements, CancellationToken cancellationToken);

    Task<NetworkHoldings> ReadHoldingsAsync(TokenNetwork network, IReadOnlyList<string> accountIds, CancellationToken cancellationToken);
}

public interface IMovementsForTheNetwork
{
    Task<IReadOnlyList<TokenMovement>> ListWaitingAsync(TokenNetwork network, int count, CancellationToken cancellationToken);

    Task MarkRecordedAsync(TokenNetwork network, IReadOnlyList<TokenMovement> movements, string transaction, CancellationToken cancellationToken);

    Task<LedgerBook> ReadBookAsync(TokenNetwork network, CancellationToken cancellationToken);
}
