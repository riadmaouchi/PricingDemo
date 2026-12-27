using NSubstitute;
using StackExchange.Redis;
using TraderAgent.Adapters.DeskState;
using TraderAgent.Entities;

namespace TraderAgent.Adapters.Tests;

public sealed class ActionProposalsOnValkeyTests
{
    private static readonly ActionProposal Proposal = ActionProposal.Of(
        Guid.Parse("0199a000-0000-7000-8000-000000000001"),
        "ada",
        new ProposedAction(DeskAction.WidenSpread, Guid.Parse("0199a000-0000-7000-8000-000000000007"), 5, 2, 12, "thin market"),
        new DateTimeOffset(2026, 12, 28, 15, 0, 0, TimeSpan.Zero),
        TimeSpan.FromSeconds(30));

    private static readonly RedisKey LatestKey = "desk:agent:proposals:ada";

    private readonly IDatabase database = Substitute.For<IDatabase>();
    private readonly ITransaction transaction = Substitute.For<ITransaction>();
    private readonly ValkeyActionProposals proposals;

    public ActionProposalsOnValkeyTests()
    {
        var valkey = Substitute.For<IConnectionMultiplexer>();
        valkey.GetDatabase(Arg.Any<int>(), Arg.Any<object?>()).Returns(database);
        database.CreateTransaction(Arg.Any<object?>()).Returns(transaction);
        proposals = new ValkeyActionProposals(valkey, TimeSpan.FromDays(30));
    }

    private object?[] InTheTransaction(string method) => transaction.ReceivedCalls().Single(call => call.GetMethodInfo().Name == method).GetArguments();

    [Fact]
    public async Task A_proposal_and_its_place_in_the_list_are_written_in_one_transaction_and_expire()
    {
        await proposals.KeepAsync(Proposal);

        var written = InTheTransaction(nameof(ITransaction.StringSetAsync));
        ((RedisKey)written[0]!).ShouldBe(ValkeyActionProposals.KeyOf("ada", Proposal.Id));
        written[2]?.ToString().ShouldBe("EX 2592000");
        var listed = InTheTransaction(nameof(ITransaction.SortedSetAddAsync));
        ((RedisKey)listed[0]!, (RedisValue)listed[1]!, (double)listed[2]!).ShouldBe((LatestKey, (RedisValue)Proposal.Id.ToString("N"), Proposal.ProposedAt.ToUnixTimeMilliseconds()));
        var forgotten = InTheTransaction(nameof(ITransaction.SortedSetRemoveRangeByRankAsync));
        ((RedisKey)forgotten[0]!, (long)forgotten[1]!, (long)forgotten[2]!).ShouldBe((LatestKey, 0, -5_001));
        ((RedisKey)InTheTransaction(nameof(ITransaction.KeyExpireAsync))[0]!).ShouldBe(LatestKey);
        await transaction.Received(1).ExecuteAsync(Arg.Any<CommandFlags>());
    }

    [Fact]
    public async Task The_list_reads_the_newest_proposals_and_skips_those_that_expired()
    {
        await proposals.KeepAsync(Proposal);
        var json = (RedisValue)InTheTransaction(nameof(ITransaction.StringSetAsync))[1]!;
        var gone = Guid.NewGuid();
        database.SortedSetRangeByRankAsync(LatestKey, 0, 49, Order.Descending, Arg.Any<CommandFlags>()).Returns([gone.ToString("N"), Proposal.Id.ToString("N")]);
        database.StringGetAsync(
            Arg.Is<RedisKey[]>(keys => keys.SequenceEqual(new[] { ValkeyActionProposals.KeyOf("ada", gone), ValkeyActionProposals.KeyOf("ada", Proposal.Id) })),
            Arg.Any<CommandFlags>()).Returns([RedisValue.Null, json]);

        (await proposals.LatestAsync("ada")).ShouldBe([Proposal]);
    }

    [Fact]
    public async Task The_history_reads_every_proposal_since_an_instant()
    {
        await proposals.KeepAsync(Proposal);
        var json = (RedisValue)InTheTransaction(nameof(ITransaction.StringSetAsync))[1]!;
        var since = Proposal.ProposedAt.AddDays(-6);
        database.SortedSetRangeByScoreAsync(LatestKey, since.ToUnixTimeMilliseconds()).Returns([Proposal.Id.ToString("N")]);
        database.StringGetAsync(
            Arg.Is<RedisKey[]>(keys => keys.SequenceEqual(new[] { ValkeyActionProposals.KeyOf("ada", Proposal.Id) })),
            Arg.Any<CommandFlags>()).Returns([json]);

        (await proposals.SinceAsync("ada", since)).ShouldBe([Proposal]);
    }

    [Fact]
    public async Task Proposed_marks_are_read_back_as_they_were_proposed()
    {
        var marking = Proposal with { Proposed = new ProposedAction(DeskAction.ChangeDeskMarks, null, null, 1.5m, 4, "the smile lags", new ProposedMarks("BTC", new DateOnly(2027, 1, 29), 1.50m, -0.5m)) };
        await proposals.KeepAsync(marking);
        database.StringGetAsync(ValkeyActionProposals.KeyOf("ada", marking.Id), Arg.Any<CommandFlags>()).Returns((RedisValue)InTheTransaction(nameof(ITransaction.StringSetAsync))[1]!);

        (await proposals.ReadAsync("ada", marking.Id)).ShouldBe(marking);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_proposal_is_replaced_only_while_it_is_still_the_one_read(bool isUnchanged)
    {
        transaction.ExecuteAsync(Arg.Any<CommandFlags>()).Returns(isUnchanged);

        (await proposals.ReplaceAsync(Proposal, Proposal.Done())).ShouldBe(isUnchanged);

        transaction.Received(1).AddCondition(Arg.Any<Condition>());
        ((RedisValue)InTheTransaction(nameof(ITransaction.StringSetAsync))[1]!).ToString().ShouldContain("\"Done\"");
    }
}
