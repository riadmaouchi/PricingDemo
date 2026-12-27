using System.Diagnostics.Metrics;
using ContainerReadiness;
using DotNet.Testcontainers.Builders;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using StackExchange.Redis;
using Testcontainers.Redis;
using TraderAgent.Adapters.DeskState;
using TraderAgent.Adapters.Model;
using TraderAgent.Entities;

namespace TraderAgent.Adapters.IntegrationTests;

public sealed class DeskEventsOnValkeyTests : IAsyncLifetime
{
    private static readonly DeskEvent Silent = new(DeskEventKind.VenueWentSilent, "BTC:Deribit", "Deribit is silent.");
    private static readonly DeskEvent Exposed = new(DeskEventKind.ExposureNearItsLimit, "vega", "The net vega is 4,100.");

    private readonly RedisContainer deskState = new RedisBuilder("valkey/valkey:8.1").WithWaitStrategy(Wait.ForUnixContainer().AddCustomWaitStrategy(new ValkeyAnswersPing())).Build();
    private readonly ServiceProvider metering = new ServiceCollection().AddMetrics().BuildServiceProvider();
    private readonly FakeTimeProvider time = new(new DateTimeOffset(2026, 12, 28, 15, 0, 0, TimeSpan.Zero));

    public async ValueTask InitializeAsync() => await deskState.StartAsync(TestContext.Current.CancellationToken);

    public async ValueTask DisposeAsync()
    {
        await metering.DisposeAsync();
        await deskState.DisposeAsync();
    }

    private async Task<ConnectionMultiplexer> ConnectAsync() => await ConnectionMultiplexer.ConnectAsync(deskState.GetConnectionString());

    private ValkeyDeskEventsTold ToldBy(ConnectionMultiplexer replica, int mostPerHour = 20) =>
        new(replica, mostPerHour, TimeSpan.FromMinutes(15), new TraderAgentMetrics(metering.GetRequiredService<IMeterFactory>()), time);

    [Fact]
    public async Task One_event_is_told_once_whatever_the_replica_that_saw_it_and_to_each_trader()
    {
        await using var valkey = await ConnectAsync();
        await using var anotherReplica = await ConnectAsync();

        var taken = await Task.WhenAll(ToldBy(valkey).TakeAsync("ada", [Silent]), ToldBy(anotherReplica).TakeAsync("ada", [Silent]));

        taken.SelectMany(events => events).ShouldBe([Silent]);
        (await ToldBy(valkey).TakeAsync("ada", [Silent, Exposed])).ShouldBe([Exposed]);
        (await ToldBy(valkey).TakeAsync("grace", [Silent])).ShouldBe([Silent]);
        (await valkey.GetDatabase().KeyTimeToLiveAsync($"desk:agent:event-told:ada:{Silent.Key}")).ShouldNotBeNull().ShouldBeInRange(TimeSpan.FromMinutes(14), TimeSpan.FromMinutes(15));
    }

    [Fact]
    public async Task An_hour_holds_a_limited_number_of_answers_and_an_event_given_back_frees_one()
    {
        await using var valkey = await ConnectAsync();
        var told = ToldBy(valkey, mostPerHour: 1);

        (await told.TakeAsync("ada", [Silent])).ShouldBe([Silent]);
        (await told.TakeAsync("ada", [Exposed])).ShouldBeEmpty();
        await told.GiveBackAsync("ada", [Silent]);
        (await told.TakeAsync("ada", [Silent])).ShouldBe([Silent]);
        time.Advance(TimeSpan.FromHours(1));

        (await told.TakeAsync("ada", [Exposed])).ShouldBe([Exposed]);
    }

    [Fact]
    public async Task A_sight_is_read_back_by_any_replica_until_the_trader_stops_looking()
    {
        await using var valkey = await ConnectAsync();
        await using var anotherReplica = await ConnectAsync();
        await new ValkeyDeskSights(valkey, TimeSpan.FromMinutes(1)).KeepAsync("ada", new DeskSight([Silent, Exposed]));

        var sights = new ValkeyDeskSights(anotherReplica, TimeSpan.FromMinutes(1));

        (await sights.ReadAsync("ada")).ShouldNotBeNull().Holding.ShouldBe([Silent, Exposed]);
        (await sights.ReadAsync("grace")).ShouldBeNull();
        (await valkey.GetDatabase().KeyTimeToLiveAsync(ValkeyDeskSights.KeyOf("ada"))).ShouldNotBeNull().ShouldBeLessThanOrEqualTo(TimeSpan.FromMinutes(1));
    }
}
