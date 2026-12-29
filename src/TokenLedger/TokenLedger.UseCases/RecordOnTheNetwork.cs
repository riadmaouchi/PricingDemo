namespace TokenLedger.UseCases;

public sealed class RecordOnTheNetwork(ITokenNetwork tokenNetwork, IMovementsForTheNetwork movements)
{
    public const int MovementsPerTransaction = 50;

    public async Task<int> RecordWhatWaitsAsync(CancellationToken cancellationToken)
    {
        var network = await tokenNetwork.OpenAsync(cancellationToken);
        var recorded = 0;
        while (await movements.ListWaitingAsync(network, MovementsPerTransaction, cancellationToken) is { Count: > 0 } waiting)
        {
            var transaction = await tokenNetwork.RecordAsync(network, waiting, cancellationToken);
            await movements.MarkRecordedAsync(network, waiting, transaction, cancellationToken);
            recorded += waiting.Count;
        }

        return recorded;
    }
}
