using Grpc.Core;
using Instruments.Contracts.Grpc;
using Instruments.Entities;
using Instruments.UseCases;

namespace Instruments.Api;

public sealed class GrpcOptionChainCatalogService(BrowseOptionContracts browseOptionContracts, TimeProvider timeProvider) : OptionChainCatalogService.OptionChainCatalogServiceBase
{
    public override async Task<ListTradedExpiriesResponse> ListTradedExpiries(ListTradedExpiriesRequest request, ServerCallContext context)
    {
        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        var expiries = await browseOptionContracts.ListTradedExpiriesAsync(today, context.CancellationToken);
        var response = new ListTradedExpiriesResponse();
        response.Expiries.AddRange(expiries.Select(expiry => new TradedExpiry
        {
            UnderlyingSymbol = expiry.UnderlyingSymbol,
            ExpiryDate = expiry.ExpiryDate.ToCalendarDate(),
            TradedContracts = expiry.ListedContracts,
        }));
        return response;
    }

    public override async Task<GetListedOptionChainResponse> GetListedOptionChain(GetListedOptionChainRequest request, ServerCallContext context)
    {
        if (string.IsNullOrWhiteSpace(request.UnderlyingSymbol) || request.ExpiryDate is null)
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "Underlying symbol and expiry date are required."));
        }

        var contracts = await browseOptionContracts.ListChainAsync(
            new OptionChainKey(request.UnderlyingSymbol, request.ExpiryDate.ToDateOnly()),
            context.CancellationToken);
        var response = new GetListedOptionChainResponse();
        response.Contracts.AddRange(contracts.Select(ToListedOptionContract));
        return response;
    }

    private static ListedOptionContract ToListedOptionContract(OptionContract contract)
    {
        var listed = new ListedOptionContract
        {
            OptionId = contract.Id.ToString(),
            Symbol = contract.Symbol,
            Right = contract.Right == Entities.OptionRight.Call ? Contracts.Grpc.OptionRight.Call : Contracts.Grpc.OptionRight.Put,
            Strike = contract.Strike.ToDecimalValue(),
        };
        listed.VenueListings.AddRange(contract.VenueListings.Select(ToGrpcVenueListing));
        return listed;
    }

    private static Contracts.Grpc.VenueListing ToGrpcVenueListing(Entities.VenueListing listing)
    {
        var venueListing = new Contracts.Grpc.VenueListing
        {
            Venue = listing.Venue,
            VenueSymbol = listing.VenueSymbol,
            PremiumCurrency = listing.PremiumCurrency,
            ContractMultiplier = listing.ContractMultiplier.ToDecimalValue(),
            MinimumQuantity = listing.MinimumQuantity.ToDecimalValue(),
            BaseTickSize = listing.TickSizes.BaseTickSize.ToDecimalValue(),
            DelistedAt = listing.DelistedAt is { } delistedAt ? Google.Protobuf.WellKnownTypes.Timestamp.FromDateTimeOffset(delistedAt) : null,
        };
        venueListing.TickSizeSteps.AddRange(listing.TickSizes.Steps.Select(step => new Contracts.Grpc.TickSizeStep
        {
            FromPrice = step.FromPrice.ToDecimalValue(),
            TickSize = step.TickSize.ToDecimalValue(),
        }));
        return venueListing;
    }
}
