namespace Instruments.Entities;

public sealed class OptionChainListing
{
    public const int MaximumStrikesPerChain = 2_000;

    private OptionChainListing(IReadOnlyList<OptionContract> contracts, OptionContractRejection? rejection)
    {
        Contracts = contracts;
        Rejection = rejection;
    }

    public IReadOnlyList<OptionContract> Contracts { get; }

    public OptionContractRejection? Rejection { get; }

    public bool IsAccepted => Rejection is null;

    public static OptionChainListing Rejected(OptionContractRejection rejection) => new([], rejection);

    public static OptionChainListing ListCallsAndPuts(
        string underlyingSymbol,
        DateOnly expiryDate,
        IReadOnlyCollection<decimal> strikes,
        IReadOnlyCollection<ListedVenueOption> venueOptions,
        DateTimeOffset listedAt)
    {
        if (string.IsNullOrWhiteSpace(underlyingSymbol))
        {
            return Rejected(OptionContractRejection.UnderlyingSymbolMissing);
        }

        if (strikes.Count == 0)
        {
            return Rejected(OptionContractRejection.NoStrikeProvided);
        }

        if (strikes.Count > MaximumStrikesPerChain)
        {
            return Rejected(OptionContractRejection.ChainTooLarge);
        }

        if (strikes.Any(strike => strike <= 0))
        {
            return Rejected(OptionContractRejection.StrikeNotPositive);
        }

        if (expiryDate <= DateOnly.FromDateTime(listedAt.UtcDateTime))
        {
            return Rejected(OptionContractRejection.ExpiryNotInFuture);
        }

        var normalizedUnderlyingSymbol = NormalizeUnderlyingSymbol(underlyingSymbol);
        var contracts = strikes
            .Distinct()
            .Order()
            .SelectMany(strike => new[]
            {
                OptionContract.CreateListed(normalizedUnderlyingSymbol, OptionRight.Call, strike, expiryDate, listedAt),
                OptionContract.CreateListed(normalizedUnderlyingSymbol, OptionRight.Put, strike, expiryDate, listedAt),
            })
            .ToList();
        foreach (var contract in contracts)
        {
            foreach (var venueOption in venueOptions.Where(option => option.Strike == contract.Strike && option.Right == contract.Right))
            {
                contract.ListOnVenue(venueOption.Listing);
            }
        }

        return new OptionChainListing(contracts, null);
    }

    public static IReadOnlyList<OptionContract> ListMissingStrikes(
        OptionChainKey chainKey,
        IReadOnlyCollection<OptionContract> listedContracts,
        IReadOnlyCollection<decimal> offeredStrikes,
        DateTimeOffset listedAt)
    {
        var listedStrikes = listedContracts.Select(contract => contract.Strike).ToHashSet();
        return
        [
            .. offeredStrikes
                .Where(strike => strike > 0 && !listedStrikes.Contains(strike))
                .Distinct()
                .Order()
                .SelectMany(strike => new[]
                {
                    OptionContract.CreateListed(chainKey.UnderlyingSymbol, OptionRight.Call, strike, chainKey.ExpiryDate, listedAt),
                    OptionContract.CreateListed(chainKey.UnderlyingSymbol, OptionRight.Put, strike, chainKey.ExpiryDate, listedAt),
                }),
        ];
    }

    public static string NormalizeUnderlyingSymbol(string underlyingSymbol) => underlyingSymbol.Trim().ToUpperInvariant();
}
