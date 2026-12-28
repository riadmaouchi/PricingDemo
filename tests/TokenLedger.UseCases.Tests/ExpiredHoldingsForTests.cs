using TokenLedger.Entities;

namespace TokenLedger.UseCases.Tests;

internal sealed class ExpiredHoldingsForTests : IExpiredHoldings
{
    public List<OptionHolding> Held { get; } = [];

    public Dictionary<Expiry, decimal> KeptPrices { get; } = [];

    public HashSet<string> WithoutTokens { get; } = [];

    public List<(ExpiryResult Result, DateTimeOffset Now)> Closed { get; } = [];

    public List<DateOnly> ReadUntil { get; } = [];

    public Task<IReadOnlyList<OptionHolding>> ListOfClientsAsync(DateOnly expiringUntil, CancellationToken cancellationToken)
    {
        ReadUntil.Add(expiringUntil);
        return Task.FromResult<IReadOnlyList<OptionHolding>>(Held);
    }

    public Task<decimal?> FindDeliveryPriceAsync(Expiry expiry, CancellationToken cancellationToken) =>
        Task.FromResult<decimal?>(KeptPrices.TryGetValue(expiry, out var price) ? price : null);

    public Task KeepDeliveryPriceAsync(Expiry expiry, decimal deliveryPrice, CancellationToken cancellationToken)
    {
        KeptPrices.TryAdd(expiry, deliveryPrice);
        return Task.CompletedTask;
    }

    public Task<bool> CloseAgainstPaymentAsync(ExpiryResult result, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (WithoutTokens.Contains(result.Payer))
        {
            return Task.FromResult(false);
        }

        Closed.Add((result, now));
        return Task.FromResult(true);
    }
}

internal sealed class DeliveryPricesForTests : IDeliveryPrices
{
    public Dictionary<Expiry, decimal> Published { get; } = [];

    public List<Expiry> Asked { get; } = [];

    public Task<decimal?> FindAsync(Expiry expiry, CancellationToken cancellationToken)
    {
        Asked.Add(expiry);
        return Task.FromResult<decimal?>(Published.TryGetValue(expiry, out var price) ? price : null);
    }
}

internal sealed class OptionTermsForTests : IOptionTerms
{
    public DateTimeOffset ExpiresAt(Expiry expiry) => new(expiry.Date, new TimeOnly(8, 0), TimeSpan.Zero);

    public decimal UnitsPerContract(string underlyingSymbol) => underlyingSymbol == "SPX" ? 100m : 1m;
}
