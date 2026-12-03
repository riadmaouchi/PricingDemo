using System.Runtime.CompilerServices;
using Instruments.UseCases;
using Polly;

namespace Instruments.Adapters.Catalogs;

public sealed class VenueCatalogOutageTranslator(IOptionChainCatalog venueCatalog) : IOptionChainCatalog
{
    public string VenueName => venueCatalog.VenueName;

    public async IAsyncEnumerable<ListOptionChainCommand> ListAvailableChainsAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await using var chains = venueCatalog.ListAvailableChainsAsync(cancellationToken).GetAsyncEnumerator(cancellationToken);
        while (true)
        {
            try
            {
                if (!await chains.MoveNextAsync())
                {
                    yield break;
                }
            }
            catch (ExecutionRejectedException rejection)
            {
                throw new VenueCatalogUnavailableException(VenueName, rejection);
            }

            yield return chains.Current;
        }
    }
}
