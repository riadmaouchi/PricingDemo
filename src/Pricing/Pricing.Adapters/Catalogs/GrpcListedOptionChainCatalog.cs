using Instruments.Contracts.Grpc;
using InternalServices;
using Pricing.Entities;
using Pricing.UseCases;

namespace Pricing.Adapters.Catalogs;

public sealed class GrpcListedOptionChainCatalog(
    OptionChainCatalogService.OptionChainCatalogServiceClient client,
    InternalServiceAddresses addresses,
    IOptionExpirySchedule expirySchedule,
    TimeProvider timeProvider) : IListedOptionChainCatalog
{
    public async Task<OptionChain?> FindListedChainAsync(OptionChainKey chainKey, CancellationToken cancellationToken)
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
                ReferenceTickSchedule(contract)))
            .ToList();
        return new OptionChain(chainKey, listedOptions, expirySchedule.ExpiresAt(chainKey.UnderlyingSymbol, chainKey.ExpiryDate));
    }

    private static readonly string[] DollarPremiumCurrencies = ["USD", "USDC", "USDT"];

    public static PremiumTickSchedule? ReferenceTickSchedule(ListedOptionContract contract)
    {
        var listing = contract.VenueListings
            .Where(listing => listing.DelistedAt is null && listing.BaseTickSize is not null)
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
