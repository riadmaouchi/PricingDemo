using NSubstitute;
using StackExchange.Redis;
using TraderAgent.Adapters.DeskState;
using TraderAgent.Entities;

namespace TraderAgent.Adapters.Tests;

public sealed class DeskStateOnValkeyTests
{
    private static readonly DateOnly Day = new(2026, 12, 24);

    private readonly IDatabase database = Substitute.For<IDatabase>();
    private readonly IConnectionMultiplexer valkey = Substitute.For<IConnectionMultiplexer>();

    public DeskStateOnValkeyTests() => valkey.GetDatabase(Arg.Any<int>(), Arg.Any<object?>()).Returns(database);

    private object?[] SingleCallOf(string method) => database.ReceivedCalls().Single(call => call.GetMethodInfo().Name == method).GetArguments();

    [Fact]
    public async Task A_conversation_is_kept_per_trader_and_day_for_its_retention_and_read_back()
    {
        var conversations = new ValkeyTraderConversations(valkey, TimeSpan.FromDays(30));
        database.StringGetAsync((RedisKey)"desk:agent:conversations:ada:2026-12-24", Arg.Any<CommandFlags>()).Returns((RedisValue)"kept");

        await conversations.KeepAsync("ada", Day, "conversation");

        var write = SingleCallOf(nameof(IDatabase.StringSetAsync));
        (((RedisKey)write[0]!).ToString(), ((RedisValue)write[1]!).ToString(), write[2]?.ToString()).ShouldBe(("desk:agent:conversations:ada:2026-12-24", "conversation", "EX 2592000"));
        (await conversations.ReadAsync("ada", Day)).ShouldBe("kept");
        (await conversations.ReadAsync("ada", Day.AddDays(1))).ShouldBeNull();
        (await conversations.ReadAsync("grace", Day)).ShouldBeNull();
    }

    [Fact]
    public async Task Tokens_are_added_in_one_step_per_trader_and_day_and_kept_for_the_longest_review()
    {
        var ledger = new ValkeyTokenLedger(valkey);
        database.ScriptEvaluateAsync(Arg.Any<string>(), Arg.Any<RedisKey[]?>(), Arg.Any<RedisValue[]?>(), Arg.Any<CommandFlags>()).Returns(RedisResult.Create(150));
        database.StringGetAsync((RedisKey)"desk:agent:tokens:ada:2026-12-24", Arg.Any<CommandFlags>()).Returns(150);

        (await ledger.SpendAsync("ada", Day, 50)).ShouldBe(150);

        var script = SingleCallOf(nameof(IDatabase.ScriptEvaluateAsync));
        ((string)script[0]!).ShouldContain("INCRBY");
        ((string)script[0]!).ShouldContain("EXPIRE");
        ((RedisKey[])script[1]!).ShouldBe([(RedisKey)"desk:agent:tokens:ada:2026-12-24"]);
        ((RedisValue[])script[2]!).ShouldBe([50, 2_678_400]);
        (await ledger.SpentAsync("ada", Day)).ShouldBe(150);
        (await ledger.SpentAsync("grace", Day)).ShouldBe(0);
    }

    [Fact]
    public async Task The_tokens_of_each_day_are_read_together_and_a_day_without_any_is_zero()
    {
        database.StringGetAsync(
            Arg.Is<RedisKey[]>(keys => keys.SequenceEqual(new RedisKey[] { "desk:agent:tokens:ada:2026-12-23", "desk:agent:tokens:ada:2026-12-24" })),
            Arg.Any<CommandFlags>()).Returns([RedisValue.Null, 150]);

        (await new ValkeyTokenLedger(valkey).SpentOnAsync("ada", [Day.AddDays(-1), Day])).ShouldBe([new DayOfTokens(Day.AddDays(-1), 0), new DayOfTokens(Day, 150)]);
    }

    [Fact]
    public async Task The_assistant_is_switched_off_for_one_trader_until_switched_on_again()
    {
        var agentSwitch = new ValkeyAgentSwitch(valkey);
        database.KeyExistsAsync((RedisKey)"desk:agent:switched-off:ada", Arg.Any<CommandFlags>()).Returns(true);

        (await agentSwitch.IsOffAsync("ada")).ShouldBeTrue();
        (await agentSwitch.IsOffAsync("grace")).ShouldBeFalse();
        await agentSwitch.SwitchAsync("ada", isOff: true);
        ((RedisKey)SingleCallOf(nameof(IDatabase.StringSetAsync))[0]!).ToString().ShouldBe("desk:agent:switched-off:ada");
        await agentSwitch.SwitchAsync("ada", isOff: false);
        await database.Received(1).KeyDeleteAsync((RedisKey)"desk:agent:switched-off:ada", Arg.Any<CommandFlags>());
    }

    [Fact]
    public async Task One_replica_answers_a_trader_at_a_time_and_frees_only_its_own_answer()
    {
        var answers = new ValkeyAnswersInProgress(valkey);
        database.LockTakeAsync((RedisKey)"desk:agent:answering:ada", Arg.Any<RedisValue>(), TimeSpan.FromSeconds(210), Arg.Any<CommandFlags>()).Returns(true, false);

        var first = await answers.TryStartAsync("ada", TimeSpan.FromSeconds(210));
        var second = await answers.TryStartAsync("ada", TimeSpan.FromSeconds(210));

        second.ShouldBeNull();
        await first.ShouldNotBeNull().DisposeAsync();
        var taken = database.ReceivedCalls().Where(call => call.GetMethodInfo().Name == nameof(IDatabase.LockTakeAsync)).Select(call => (RedisValue)call.GetArguments()[1]!).ToArray();
        taken.Distinct().Count().ShouldBe(2);
        await database.Received(1).LockReleaseAsync((RedisKey)"desk:agent:answering:ada", taken[0], Arg.Any<CommandFlags>());
    }
}
