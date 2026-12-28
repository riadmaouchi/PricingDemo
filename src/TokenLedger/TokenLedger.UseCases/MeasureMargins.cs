using TokenLedger.Entities;

namespace TokenLedger.UseCases;

public interface IOptionStress
{
    Task<IReadOnlyDictionary<Guid, StressedOption>> ValueAsync(Expiry expiry, IReadOnlyCollection<Guid> optionIds, CancellationToken cancellationToken);
}

public sealed class MeasureMargins(
    ITokenLedger ledger,
    ITradeSettlements settlements,
    IExpiredHoldings expiredHoldings,
    IOptionStress optionStress,
    IOptionTerms terms,
    IReferencePeg referencePeg,
    TimeProvider timeProvider)
{
    public async Task<ClientMargin> MeasureAsync(string accountId, CancellationToken cancellationToken) =>
        (await MeasureAsync([accountId], cancellationToken)).Single();

    public async Task<IReadOnlyList<ClientMargin>> MeasureAsync(IReadOnlyCollection<string> accountIds, CancellationToken cancellationToken)
    {
        var haircut = TokenHaircut.Of(await referencePeg.ReadAsync(cancellationToken));
        var held = new List<(string AccountId, decimal Pledged, IReadOnlyList<OptionHolding> Options)>();
        foreach (var accountId in accountIds)
        {
            var account = await ledger.FindAccountAsync(accountId, cancellationToken);
            var options = await settlements.ListHoldingsAsync(accountId, cancellationToken);
            held.Add((accountId, account?.Pledged ?? 0m, options.Any(option => option.Quantity < 0m) ? options : []));
        }

        var stressed = await StressAsync([.. held.SelectMany(account => account.Options).Select(holding => holding.Option).DistinctBy(option => option.OptionId)], cancellationToken);
        return
        [
            .. held.Select(account => new ClientMargin(
                account.AccountId,
                account.Pledged,
                haircut,
                ClientMargin.RequiredFor([.. account.Options.Select(holding =>
                    new MarginedOption(holding, terms.UnitsPerContract(holding.Option.UnderlyingSymbol), stressed.GetValueOrDefault(holding.Option.OptionId)))]))),
        ];
    }

    private async Task<Dictionary<Guid, StressedOption>> StressAsync(DeliveredOption[] options, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var expiries = options.GroupBy(option => new Expiry(option.UnderlyingSymbol, option.ExpiryDate)).ToLookup(expiry => now >= terms.ExpiresAt(expiry.Key));
        var stressed = new Dictionary<Guid, StressedOption>();
        foreach (var expired in expiries[true])
        {
            if (await expiredHoldings.FindDeliveryPriceAsync(expired.Key, cancellationToken) is { } deliveryPrice)
            {
                foreach (var option in expired)
                {
                    stressed[option.OptionId] = StressedOption.Fixed(option.IntrinsicValueAt(deliveryPrice));
                }
            }
        }

        var listed = await Task.WhenAll(expiries[false].Select(expiry => optionStress.ValueAsync(expiry.Key, [.. expiry.Select(option => option.OptionId)], cancellationToken)));
        foreach (var (optionId, value) in listed.SelectMany(values => values))
        {
            stressed[optionId] = value;
        }

        return stressed;
    }
}
