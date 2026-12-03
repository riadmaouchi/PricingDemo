using PricingParameters.Entities;

namespace PricingParameters.UseCases;

public interface IUnderlyingPricingParametersRepository
{
    Task<UnderlyingPricingParameters?> FindAsync(string underlyingSymbol, CancellationToken cancellationToken);

    Task<IReadOnlyList<UnderlyingPricingParameters>> ListAllAsync(CancellationToken cancellationToken);

    void Add(UnderlyingPricingParameters parameters);

    void Record(PricingParametersRevision revision);

    Task<IReadOnlyList<PricingParametersRevision>> ListRevisionsAsync(string underlyingSymbol, int count, CancellationToken cancellationToken);

    Task<bool> TryCommitAsync(CancellationToken cancellationToken);
}
