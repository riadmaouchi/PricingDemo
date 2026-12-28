using PricingParameters.Entities;

namespace PricingParameters.UseCases;

public sealed class SetUnderlyingPricingParameters(
    IUnderlyingPricingParametersRepository repository,
    IPricingParametersChangeNotifier notifier,
    TimeProvider timeProvider)
{
    public async Task<PricingParametersChangeResult> ExecuteAsync(SetUnderlyingPricingParametersCommand command, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var normalizedSymbol = UnderlyingPricingParameters.NormalizeUnderlyingSymbol(command.UnderlyingSymbol);
        var existing = await repository.FindAsync(normalizedSymbol, cancellationToken);
        var before = existing?.LatestRevision;
        var result = (existing, command.ExpectedVersion) switch
        {
            (null, null) => UnderlyingPricingParameters.Define(normalizedSymbol, command.Volatility, command.RiskFreeRate, command.DividendYield, now, command.Hold, command.Author),
            (null, _) or (_, null) => PricingParametersChangeResult.Rejected(PricingParametersRejection.VersionConflict),
            ({ } current, { } expectedVersion) => current.Revise(command.Volatility, command.RiskFreeRate, command.DividendYield, expectedVersion, now, command.Hold, command.Author, command.Reason),
        };

        if (result.Parameters is not { } changedParameters)
        {
            return result;
        }

        if (existing is null)
        {
            repository.Add(changedParameters);
        }

        repository.Record(changedParameters.LatestRevision);
        notifier.NotifyChanged(changedParameters);
        if (TraderPricingDecision.OfChange(before, changedParameters.LatestRevision) is { } decision)
        {
            notifier.NotifyDecided(decision);
        }

        return await repository.TryCommitAsync(cancellationToken)
            ? result
            : PricingParametersChangeResult.Rejected(PricingParametersRejection.VersionConflict);
    }
}
