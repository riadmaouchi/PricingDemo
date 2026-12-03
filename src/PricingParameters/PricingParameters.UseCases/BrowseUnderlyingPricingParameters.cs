using PricingParameters.Entities;

namespace PricingParameters.UseCases;

public sealed class BrowseUnderlyingPricingParameters(IUnderlyingPricingParametersRepository repository)
{
    public Task<UnderlyingPricingParameters?> FindAsync(string underlyingSymbol, CancellationToken cancellationToken) =>
        repository.FindAsync(UnderlyingPricingParameters.NormalizeUnderlyingSymbol(underlyingSymbol), cancellationToken);

    public const int MostRevisionsListed = 100;

    public Task<IReadOnlyList<UnderlyingPricingParameters>> ListAllAsync(CancellationToken cancellationToken) =>
        repository.ListAllAsync(cancellationToken);

    public Task<IReadOnlyList<PricingParametersRevision>> ListRevisionsAsync(string underlyingSymbol, int count, CancellationToken cancellationToken) =>
        repository.ListRevisionsAsync(UnderlyingPricingParameters.NormalizeUnderlyingSymbol(underlyingSymbol), Math.Clamp(count, 1, MostRevisionsListed), cancellationToken);
}
