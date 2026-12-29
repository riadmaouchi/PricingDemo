using Instruments.Contracts.Grpc;
using InternalServices;
using Pricing.Entities;
using Pricing.UseCases;

namespace Pricing.Adapters.Catalogs;

public sealed class GrpcListedOptionChainCatalog(
    OptionChainCatalogService.OptionChainCatalogServiceClient client,
    InternalServiceAddresses addresses,
    IOptionExpirySchedule expirySchedule,
    TimeProvider timeProvider) : IListedOptionChainCatalog, IPastOptionChainCatalog
{
    public Task<OptionChain?> FindListedChainAsync(OptionChainKey chainKey, CancellationToken cancellationToken) =>
        FindChainAsync(chainKey, null, cancellationToken);

    public Task<OptionChain?> FindChainListedAtAsync(OptionChainKey chainKey, DateTimeOffset listedAt, CancellationToken cancellationToken) =>
        FindChainAsync(chainKey, listedAt, cancellationToken);

    private async Task<OptionChain?> FindChainAsync(OptionChainKey chainKey, DateTimeOffset? listedAt, CancellationToken cancellationToken)
    {
        GetListedOptionChainResponse response;
        try
        {
            response = await client.GetListedOptionChainAsync(
                new GetListedOptionChainRequest { UnderlyingSymbol = chainKey.UnderlyingSymbol, ExpiryDate = chainKey.ExpiryDate.ToCalendarDate() },
                deadline: timeProvider.GetUtcNow().UtcDateTime.Add(addresses.CallDeadline),
                cancellationToken: cancellationToken);
        }
        catch (Grpc.Core.RpcException exception)
        {
            throw new PricingReferenceDataUnavailableException($"Listed option chain {chainKey} unavailable: {exception.StatusCode} {exception.Status.Detail}");
        }
        if (response.Contracts.Count == 0)
        {
            return null;
        }

        var listedOptions = response.Contracts
            .Select(contract => new ListedOption(
                Guid.Parse(contract.OptionId),
                contract.Right == Instruments.Contracts.Grpc.OptionRight.Call ? Entities.OptionRight.Call : Entities.OptionRight.Put,
                (double)contract.Strike.ToDecimal(),
                ReferenceTickSchedule(contract, listedAt),
                VenueTermsOf(contract, listedAt)))
            .ToList();
        return new OptionChain(chainKey, listedOptions, expirySchedule.ExpiresAt(chainKey.UnderlyingSymbol, chainKey.ExpiryDate));
    }

    private const string VenueCountingInContracts = "okx";

    public static IReadOnlyList<VenueTradingTerms> VenueTermsOf(ListedOptionContract contract, DateTimeOffset? listedAt = null) =>
        [.. contract.VenueListings
            .Where(listing => IsListedAt(listing, listedAt) && listing.MinimumQuantity is not null)
            .Select(listing => new VenueTradingTerms(listing.Venue, listing.PremiumCurrency, QuantityStepOf(listing)))];

    private static decimal QuantityStepOf(VenueListing listing) =>
        listing.MinimumQuantity.ToDecimal() * (listing.Venue == VenueCountingInContracts ? listing.ContractMultiplier?.ToDecimal() ?? 1m : 1m);

    private static bool IsListedAt(VenueListing listing, DateTimeOffset? listedAt) =>
        listing.DelistedAt is null || listing.DelistedAt.ToDateTimeOffset() > listedAt;

    private static readonly string[] DollarPremiumCurrencies = ["USD", "USDC", "USDT"];

    public static PremiumTickSchedule? ReferenceTickSchedule(ListedOptionContract contract, DateTimeOffset? listedAt = null)
    {
        var listing = contract.VenueListings
            .Where(listing => IsListedAt(listing, listedAt) && listing.BaseTickSize is not null)
            .OrderBy(listing => listing.Venue == "deribit" ? 0 : 1)
            .ThenBy(listing => DollarPremiumCurrencies.Contains(listing.PremiumCurrency) ? 0 : 1)
            .FirstOrDefault();
        return listing is null
            ? null
            : new PremiumTickSchedule(
                (double)listing.BaseTickSize.ToDecimal(),
                [.. listing.TickSizeSteps.Select(step => new PremiumTickStep((double)step.FromPrice.ToDecimal(), (double)step.TickSize.ToDecimal()))],
                !DollarPremiumCurrencies.Contains(listing.PremiumCurrency));
    }
}
