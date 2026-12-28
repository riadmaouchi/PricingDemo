using Grpc.Core;
using InternalServices;
using MarketHistory.Contracts.Grpc;
using Microsoft.Extensions.Logging.Abstractions;
using Positions.Adapters.History;
using Positions.Entities;
using Positions.UseCases;

namespace Positions.Adapters.Tests;

public sealed class OptionPricesOfTheMarketHistoryTests
{
    private static readonly DateTimeOffset Morning = new(2026, 12, 28, 0, 0, 0, TimeSpan.Zero);
    private static readonly OptionChainOfTheDesk January = new("BTC", new DateOnly(2027, 1, 29));

    private sealed class History(Func<Task<ListOptionMidsResponse>> answer) : MarketHistoryService.MarketHistoryServiceClient
    {
        public List<ListOptionMidsRequest> Asked { get; } = [];

        public override AsyncUnaryCall<ListOptionMidsResponse> ListOptionMidsAsync(ListOptionMidsRequest request, Metadata? headers = null, DateTime? deadline = null, CancellationToken cancellationToken = default)
        {
            Asked.Add(request);
            return new AsyncUnaryCall<ListOptionMidsResponse>(answer(), Task.FromResult(new Metadata()), () => Status.DefaultSuccess, () => [], () => { });
        }
    }

    private static Task<IReadOnlyDictionary<OptionTerms, decimal>> PricesFrom(History? history, CancellationToken cancellationToken) =>
        new OptionPricesOfTheMarketHistory(history, new InternalServiceAddresses(), TestClock.Current, NullLogger<OptionPricesOfTheMarketHistory>.Instance)
            .PricesAtAsync(January, Morning, cancellationToken);

    [Fact]
    public async Task The_mids_of_the_chain_at_the_instant_are_the_prices_of_its_options()
    {
        var history = new History(() => Task.FromResult(new ListOptionMidsResponse
        {
            Mids =
            {
                new RecordedOptionMid { Strike = 90_000.5m.ToDecimalValue(), Right = "Call", Price = 1_234.25m.ToDecimalValue(), Venues = 2 },
                new RecordedOptionMid { Strike = 90_000.5m.ToDecimalValue(), Right = "Put", Price = 10m.ToDecimalValue(), Venues = 1 },
            },
        }));

        var prices = await PricesFrom(history, TestContext.Current.CancellationToken);

        prices.ShouldBe(new Dictionary<OptionTerms, decimal> { [new(90_000.5m, OptionRight.Call)] = 1_234.25m, [new(90_000.5m, OptionRight.Put)] = 10m }, ignoreOrder: true);
        var asked = history.Asked.ShouldHaveSingleItem();
        (asked.UnderlyingSymbol, asked.ExpiryDate, asked.At.ToDateTimeOffset()).ShouldBe(("BTC", "2027-01-29", Morning));
    }

    [Theory]
    [InlineData(StatusCode.Unavailable)]
    [InlineData(StatusCode.PermissionDenied)]
    public async Task A_history_that_does_not_answer_leaves_the_options_without_a_price(StatusCode status)
    {
        (await PricesFrom(new History(() => Task.FromException<ListOptionMidsResponse>(new RpcException(new Status(status, "refused")))), TestContext.Current.CancellationToken))
            .ShouldBeEmpty();
    }

    [Fact]
    public async Task A_platform_without_a_history_has_no_price()
    {
        (await PricesFrom(null, TestContext.Current.CancellationToken)).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_reader_who_left_is_not_answered_as_if_the_history_were_silent()
    {
        using var left = new CancellationTokenSource();
        await left.CancelAsync();

        await Should.ThrowAsync<RpcException>(() => PricesFrom(
            new History(() => Task.FromException<ListOptionMidsResponse>(new RpcException(new Status(StatusCode.Cancelled, "left")))),
            left.Token));
    }
}
