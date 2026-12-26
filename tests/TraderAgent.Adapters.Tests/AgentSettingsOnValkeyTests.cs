using NSubstitute;
using StackExchange.Redis;
using TraderAgent.Adapters.DeskState;
using TraderAgent.Entities;
using TraderAgent.UseCases;

namespace TraderAgent.Adapters.Tests;

public sealed class AgentSettingsOnValkeyTests
{
    private static readonly RedisKey Key = "desk:agent:settings:ada";

    private readonly IDatabase database = Substitute.For<IDatabase>();
    private readonly ITransaction transaction = Substitute.For<ITransaction>();
    private readonly ValkeyAgentSettings settings;

    public AgentSettingsOnValkeyTests()
    {
        var valkey = Substitute.For<IConnectionMultiplexer>();
        valkey.GetDatabase(Arg.Any<int>(), Arg.Any<object?>()).Returns(database);
        database.CreateTransaction(Arg.Any<object?>()).Returns(transaction);
        settings = new ValkeyAgentSettings(valkey);
    }

    private object?[] InTheTransaction(string method) => transaction.ReceivedCalls().Single(call => call.GetMethodInfo().Name == method).GetArguments();

    [Fact]
    public async Task A_change_is_added_to_the_revisions_and_read_back_as_the_latest()
    {
        var revision = new AgentSettingsRevision(new DateTimeOffset(2026, 12, 28, 15, 0, 0, TimeSpan.Zero), "Ada", new Dictionary<DeskAction, ActionSetting> { [DeskAction.WidenSpread] = new(ActionAutonomy.Bounded, 2) });

        await settings.KeepAsync("ada", revision);

        var pushed = InTheTransaction(nameof(ITransaction.ListRightPushAsync));
        ((RedisKey)pushed[0]!).ShouldBe(Key);
        ((RedisValue)pushed[1]!).ToString().ShouldContain("\"Bounded\"");
        var trimmed = InTheTransaction(nameof(ITransaction.ListTrimAsync));
        ((RedisKey)trimmed[0]!, (long)trimmed[1]!, (long)trimmed[2]!).ShouldBe((Key, -50, -1));
        await transaction.Received(1).ExecuteAsync(Arg.Any<CommandFlags>());

        database.ListGetByIndexAsync(Key, -1, Arg.Any<CommandFlags>()).Returns((RedisValue)pushed[1]!);
        var read = (await settings.ReadAsync("ada")).ShouldNotBeNull();
        (read.ChosenAt, read.ChosenBy).ShouldBe((revision.ChosenAt, revision.ChosenBy));
        read.Settings.ShouldBe(revision.Settings);
    }

    [Fact]
    public async Task A_trader_who_chose_nothing_has_no_revision()
    {
        database.ListGetByIndexAsync(Key, -1, Arg.Any<CommandFlags>()).Returns(RedisValue.Null);

        (await settings.ReadAsync("ada")).ShouldBeNull();
    }
}
