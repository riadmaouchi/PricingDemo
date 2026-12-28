using PricingParameters.Entities;

namespace PricingParameters.UseCases;

public sealed record HoldExpiryPricingParametersCommand(
    string UnderlyingSymbol,
    DateOnly ExpiryDate,
    double? Volatility,
    double? RiskFreeRate,
    double? DividendYield,
    long ExpectedVersion,
    PricingParametersAuthor? Author = null,
    string? Reason = null)
{
    public bool Releases => Volatility is null && RiskFreeRate is null && DividendYield is null;
}

public sealed class HoldExpiryPricingParameters(
    IUnderlyingPricingParametersRepository repository,
    IPricingParametersChangeNotifier notifier,
    TimeProvider timeProvider)
{
    public async Task<PricingParametersChangeResult> ExecuteAsync(HoldExpiryPricingParametersCommand command, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        if (await repository.FindAsync(UnderlyingPricingParameters.NormalizeUnderlyingSymbol(command.UnderlyingSymbol), cancellationToken) is not { } parameters)
        {
            return PricingParametersChangeResult.Rejected(PricingParametersRejection.VersionConflict);
        }

        var before = parameters.HoldOf(command.ExpiryDate);
        var result = command.Releases
            ? parameters.ReleaseExpiry(command.ExpiryDate, command.ExpectedVersion, now, command.Author)
            : parameters.HoldExpiry(
                new ExpiryPricingHold(command.ExpiryDate, command.Volatility, command.RiskFreeRate, command.DividendYield),
                command.ExpectedVersion,
                now,
                command.Author,
                command.Reason);
        if (result.Parameters is not { } changed)
        {
            return result;
        }

        repository.Record(changed.LatestRevision);
        notifier.NotifyChanged(changed);
        if (TraderPricingDecision.OfExpiry(command.ExpiryDate, before, changed.HoldOf(command.ExpiryDate), changed.LatestRevision) is { } decision)
        {
            notifier.NotifyDecided(decision);
        }

        return await repository.TryCommitAsync(cancellationToken)
            ? result
            : PricingParametersChangeResult.Rejected(PricingParametersRejection.VersionConflict);
    }
}
