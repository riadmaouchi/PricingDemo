using System.Collections.Concurrent;
using System.Globalization;
using Grpc.Core;
using Positions.Contracts.Grpc;

namespace TokenLedger.Api.IntegrationTests;

public sealed class PositionsForTests : CallInvoker
{
    public ConcurrentDictionary<(string UnderlyingSymbol, string ExpiryDate), decimal> DeliveryPrices { get; } = [];

    public ConcurrentBag<StreamBookedTradesResponse> BookedTrades { get; } = [];

    private sealed class Answers<TResponse>(IEnumerator<TResponse> answers) : IAsyncStreamReader<TResponse>
    {
        public TResponse Current => answers.Current;

        public Task<bool> MoveNext(CancellationToken cancellationToken) => Task.FromResult(answers.MoveNext());
    }

    public override AsyncUnaryCall<TResponse> AsyncUnaryCall<TRequest, TResponse>(Method<TRequest, TResponse> method, string? host, CallOptions options, TRequest request)
    {
        var asked = request.ShouldBeOfType<FindDeliveryPriceRequest>();
        var answer = new FindDeliveryPriceResponse();
        if (DeliveryPrices.TryGetValue((asked.UnderlyingSymbol, asked.ExpiryDate), out var price))
        {
            answer.Price = price.ToString(CultureInfo.InvariantCulture);
        }

        return new AsyncUnaryCall<TResponse>(Task.FromResult((TResponse)(object)answer), Task.FromResult(new Metadata()), () => Status.DefaultSuccess, () => [], () => { });
    }

    public override TResponse BlockingUnaryCall<TRequest, TResponse>(Method<TRequest, TResponse> method, string? host, CallOptions options, TRequest request) =>
        throw new NotSupportedException();

    public override AsyncServerStreamingCall<TResponse> AsyncServerStreamingCall<TRequest, TResponse>(Method<TRequest, TResponse> method, string? host, CallOptions options, TRequest request)
    {
        request.ShouldBeOfType<StreamBookedTradesRequest>();
        return new AsyncServerStreamingCall<TResponse>(new Answers<TResponse>(BookedTrades.ToArray().Cast<TResponse>().GetEnumerator()), Task.FromResult(new Metadata()), () => Status.DefaultSuccess, () => [], () => { });
    }

    public override AsyncClientStreamingCall<TRequest, TResponse> AsyncClientStreamingCall<TRequest, TResponse>(Method<TRequest, TResponse> method, string? host, CallOptions options) =>
        throw new NotSupportedException();

    public override AsyncDuplexStreamingCall<TRequest, TResponse> AsyncDuplexStreamingCall<TRequest, TResponse>(Method<TRequest, TResponse> method, string? host, CallOptions options) =>
        throw new NotSupportedException();
}
