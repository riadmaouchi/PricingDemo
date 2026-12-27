using ContainerReadiness;
using DotNet.Testcontainers.Builders;
using StackExchange.Redis;
using Testcontainers.Redis;
using TraderAgent.Adapters.DeskState;
using TraderAgent.Entities;
using TraderAgent.UseCases;

namespace TraderAgent.Adapters.IntegrationTests;

public sealed class ActionProposalsOnValkeyTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 12, 28, 15, 0, 0, TimeSpan.Zero);

    private readonly RedisContainer deskState = new RedisBuilder("valkey/valkey:8.1").WithWaitStrategy(Wait.ForUnixContainer().AddCustomWaitStrategy(new ValkeyAnswersPing())).Build();

    public async ValueTask InitializeAsync() => await deskState.StartAsync(TestContext.Current.CancellationToken);

    public async ValueTask DisposeAsync() => await deskState.DisposeAsync();

    private async Task<ConnectionMultiplexer> ConnectAsync() => await ConnectionMultiplexer.ConnectAsync(deskState.GetConnectionString());

    private static ActionProposal ProposedBy(string trader, int second) =>
        ActionProposal.Of(
            Guid.CreateVersion7(),
            trader,
            new ProposedAction(DeskAction.ShiftVolatility, Guid.NewGuid(), -1.5m, 2, 12, "le marché « bouge »"),
            Now.AddSeconds(second),
            TimeSpan.FromSeconds(30));

    [Fact]
    public async Task A_proposal_is_read_back_whole_by_any_replica_and_only_for_its_trader()
    {
        await using var valkey = await ConnectAsync();
        await using var anotherReplica = await ConnectAsync();
        var proposal = ProposedBy("ada", 0);

        await new ValkeyActionProposals(valkey, TimeSpan.FromDays(1)).KeepAsync(proposal);

        var read = new ValkeyActionProposals(anotherReplica, TimeSpan.FromDays(1));
        (await read.ReadAsync("ada", proposal.Id)).ShouldBe(proposal);
        (await read.ReadAsync("grace", proposal.Id)).ShouldBeNull();
        (await read.LatestAsync("grace")).ShouldBeEmpty();
        (await valkey.GetDatabase().KeyTimeToLiveAsync(ValkeyActionProposals.KeyOf("ada", proposal.Id))).ShouldNotBeNull();
        (await valkey.GetDatabase().KeyTimeToLiveAsync(ValkeyActionProposals.LatestKeyOf("ada"))).ShouldNotBeNull();
    }

    [Fact]
    public async Task The_latest_proposals_come_newest_first_and_the_history_goes_further_back()
    {
        await using var valkey = await ConnectAsync();
        var proposals = new ValkeyActionProposals(valkey, TimeSpan.FromDays(1));
        var kept = Enumerable.Range(0, ValkeyActionProposals.LatestShown + 2).Select(second => ProposedBy("ada", second)).ToArray();
        foreach (var proposal in kept)
        {
            await proposals.KeepAsync(proposal);
        }

        (await proposals.LatestAsync("ada")).ShouldBe(kept.Reverse().Take(ValkeyActionProposals.LatestShown));
        (await proposals.SinceAsync("ada", kept[1].ProposedAt)).ShouldBe(kept.Skip(1));
    }

    [Fact]
    public async Task The_latest_settings_of_a_trader_are_read_back_whole_and_the_older_revisions_are_bounded()
    {
        await using var valkey = await ConnectAsync();
        var settings = new ValkeyAgentSettings(valkey);
        (await settings.ReadAsync("ada")).ShouldBeNull();

        for (var bound = 0; bound < ValkeyAgentSettings.RevisionsKept + 2; bound++)
        {
            await settings.KeepAsync("ada", new AgentSettingsRevision(Now.AddSeconds(bound), "Ada", new Dictionary<DeskAction, ActionSetting> { [DeskAction.WidenSpread] = new(ActionAutonomy.Bounded, bound) }));
        }

        var latest = (await settings.ReadAsync("ada")).ShouldNotBeNull();
        (latest.ChosenAt, latest.ChosenBy).ShouldBe((Now.AddSeconds(ValkeyAgentSettings.RevisionsKept + 1), "Ada"));
        latest.Settings.ShouldHaveSingleItem().ShouldBe(KeyValuePair.Create(DeskAction.WidenSpread, new ActionSetting(ActionAutonomy.Bounded, ValkeyAgentSettings.RevisionsKept + 1)));
        (await valkey.GetDatabase().ListLengthAsync(ValkeyAgentSettings.KeyOf("ada"))).ShouldBe(ValkeyAgentSettings.RevisionsKept);
        (await settings.ReadAsync("grace")).ShouldBeNull();
    }

    [Fact]
    public async Task Two_replicas_approving_at_once_settle_a_proposal_once()
    {
        await using var valkey = await ConnectAsync();
        await using var anotherReplica = await ConnectAsync();
        ValkeyActionProposals[] replicas = [new(valkey, TimeSpan.FromDays(1)), new(anotherReplica, TimeSpan.FromDays(1))];

        for (var second = 0; second < 50; second++)
        {
            var proposal = ProposedBy("ada", second);
            await replicas[0].KeepAsync(proposal);
            var approved = proposal.ApprovedBy("ada", 12, proposal.ProposedAt.AddSeconds(1));

            var settled = await Task.WhenAll(replicas.Select(replica => replica.ReplaceAsync(proposal, approved)));

            settled.Count(won => won).ShouldBe(1);
            (await replicas[1].ReadAsync("ada", proposal.Id)).ShouldBe(approved);
        }
    }
}
