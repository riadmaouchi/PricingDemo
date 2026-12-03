namespace Instruments.UseCases;

public interface IOptionChainCatalog
{
    string VenueName { get; }

    IAsyncEnumerable<ListOptionChainCommand> ListAvailableChainsAsync(CancellationToken cancellationToken);
}
