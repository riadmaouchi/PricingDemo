using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using StackExchange.Redis;
using TraderAgent.Adapters.DeskState;
using TraderAgent.Entities;

namespace TraderAgent.Adapters.Tests;

public sealed class DeskEventsOnValkeyTests : IDisposable
{
    private static readonly DeskEvent Silent = new(DeskEventKind.VenueWentSilent, "BTC:Deribit", "Deribit is silent.");
    private static readonly DeskEvent Exposed = new(DeskEventKind.ExposureNearItsLimit, "vega", "The net vega is 4,100.");
    private static readonly RedisKey[] Keys = ["desk:agent:event-answers:ada:2026-12-28T15", "desk:agent:event-told:ada:VenueWentSilent:BTC:Deribit", "desk:agent:event-told:ada:ExposureNearItsLimit:vega"];

    private readonly IDatabase database = Substitute.For<IDatabase>();
    private readonly IConnectionMultiplexer valkey = Substitute.For<IConnectionMultiplexer>();
    private readonly CountedMeasurements measurements = new();
    private readonly ValkeyDeskEventsTold told;

    public DeskEventsOnValkeyTests()
    {
        valkey.GetDatabase(Arg.Any<int>(), Arg.Any<object?>()).Returns(database);
        told = new ValkeyDeskEventsTold(valkey, 20, TimeSpan.FromMinutes(15), measurements.Metrics, new FakeTimeProvider(new DateTimeOffset(2026, 12, 28, 15, 42, 0, TimeSpan.Zero)));
    }

    public void Dispose() => measurements.Dispose();

    private object?[] Evaluated() => database.ReceivedCalls().ShouldHaveSingleItem().GetArguments();

    [Fact]
    public async Task Only_the_events_taken_are_told_and_counted()
    {
        database.ScriptEvaluateAsync(Arg.Any<string>(), Arg.Any<RedisKey[]?>(), Arg.Any<RedisValue[]?>(), Arg.Any<CommandFlags>()).Returns(RedisResult.Create([1]));

        (await told.TakeAsync("ada", [Silent, Exposed])).ShouldBe([Exposed]);

        Evaluated()[1].ShouldBe(Keys);
        Evaluated()[2].ShouldBe(new RedisValue[] { 20, 900_000 });
        measurements.Counted.ShouldBe(["desk.agent.events 1 kind=ExposureNearItsLimit"]);
    }

    [Fact]
    public async Task Events_given_back_free_their_keys_and_their_answer()
    {
        await told.GiveBackAsync("ada", [Silent, Exposed]);

        Evaluated()[1].ShouldBe(Keys);
    }

    [Fact]
    public async Task A_sight_is_kept_for_a_while_and_read_back_whole()
    {
        var sights = new ValkeyDeskSights(valkey, TimeSpan.FromMinutes(1));
        await sights.KeepAsync("ada", new DeskSight([Silent]));
        var kept = Evaluated();
        kept[0].ShouldBe((RedisKey)"desk:agent:sight:ada");
        kept.ShouldContain(argument => argument != null && argument.ToString()!.Contains("60"));
        database.StringGetAsync("desk:agent:sight:ada", Arg.Any<CommandFlags>()).Returns((RedisValue)kept[1]!);

        (await sights.ReadAsync("ada")).ShouldNotBeNull().Holding.ShouldBe([Silent]);
        (await sights.ReadAsync("grace")).ShouldBeNull();
    }
}
