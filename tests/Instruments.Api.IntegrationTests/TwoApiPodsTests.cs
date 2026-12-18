using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using Instruments.Contracts;
using Messaging;
using Messaging.Nats;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Options;

namespace Instruments.Api.IntegrationTests;

public sealed class TwoApiPodsTests(InstrumentsApiFactory firstPod) : IClassFixture<InstrumentsApiFactory>
{
    private static readonly DateOnly NextMonthExpiry = DateOnly.FromDateTime(TestClock.Current.GetUtcNow().UtcDateTime.AddDays(30));

    private static HttpClient ClientOf(WebApplicationFactory<Program> pod, params string[] scopes)
    {
        var client = pod.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestAccessTokens.IssueFor(scopes));
        return client;
    }

    private static Task<HttpResponseMessage> ListChainAsync(WebApplicationFactory<Program> pod, string underlyingSymbol) =>
        ClientOf(pod, "instruments.write").PostAsJsonAsync(
            "/v1/option-chains",
            new { underlyingSymbol, expiryDate = NextMonthExpiry, strikes = new[] { 90m, 110m } },
            TestContext.Current.CancellationToken);

    [Fact]
    public async Task Two_pods_publish_every_listing_committed_on_either_of_them_exactly_once()
    {
        await using var secondPod = firstPod.WithWebHostBuilder(_ => { });
        var symbols = Enumerable.Range(0, 12).Select(index => $"PODS{index}").ToArray();
        var received = new ConcurrentDictionary<string, int>(StringComparer.Ordinal);
        using var listening = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        listening.CancelAfter(TimeSpan.FromSeconds(60));
        var sentinelReceived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var listener = CountListingsAsync(received, "PODSSENTINEL", sentinelReceived, listening.Token);

        WebApplicationFactory<Program>[] pods = [firstPod, secondPod];
        var responses = await Task.WhenAll(symbols.Select((symbol, index) => ListChainAsync(pods[index % 2], symbol)));
        await WaitUntilAsync(() => symbols.All(received.ContainsKey), listening.Token);
        using var sentinel = await ListChainAsync(secondPod, "PODSSENTINEL");
        await sentinelReceived.Task.WaitAsync(listening.Token);
        await listening.CancelAsync();
        await Task.WhenAny(listener);

        responses.ShouldAllBe(response => response.StatusCode == HttpStatusCode.Created);
        symbols.ShouldAllBe(symbol => received[symbol] == 1);
    }

    [Fact]
    public async Task The_same_chain_listed_at_once_on_both_pods_is_created_once_and_conflicts_on_the_other()
    {
        await using var secondPod = firstPod.WithWebHostBuilder(_ => { });

        var responses = await Task.WhenAll(ListChainAsync(firstPod, "RACE"), ListChainAsync(secondPod, "RACE"));

        responses.Select(response => response.StatusCode).ShouldBe([HttpStatusCode.Created, HttpStatusCode.Conflict], ignoreOrder: true);
        var chain = await ClientOf(secondPod, "instruments.read").GetFromJsonAsync<IReadOnlyList<OptionContractDescription>>(
            $"/v1/option-chains/RACE/{NextMonthExpiry:yyyy-MM-dd}", TestContext.Current.CancellationToken);
        chain.ShouldNotBeNull().Count.ShouldBe(4);
    }

    private async Task CountListingsAsync(ConcurrentDictionary<string, int> received, string sentinelSymbol, TaskCompletionSource sentinelReceived, CancellationToken cancellationToken)
    {
        var transport = new NatsMessageTransport(firstPod.MessagingConnection!, Options.Create(new NatsTransportOptions()));
        var serializer = new JsonMessageSerializer([InstrumentsMessagesJsonContext.Default]);
        var subscription = new Subscription(InstrumentsTopics.OptionChainListed, $"pods-{Guid.NewGuid():N}", ConsumptionMode.Competing);
        await foreach (var incoming in transport.ReceiveAsync(subscription, cancellationToken))
        {
            await incoming.AcknowledgeAsync(cancellationToken);
            var listed = serializer.Deserialize<OptionChainListed>(incoming.Payload);
            received.AddOrUpdate(listed.UnderlyingSymbol, 1, (_, count) => count + 1);
            if (listed.UnderlyingSymbol == sentinelSymbol)
            {
                sentinelReceived.TrySetResult();
            }
        }
    }

    private static async Task WaitUntilAsync(Func<bool> condition, CancellationToken cancellationToken)
    {
        while (!condition())
        {
            await Task.Delay(TimeSpan.FromMilliseconds(50), cancellationToken);
        }
    }
}
