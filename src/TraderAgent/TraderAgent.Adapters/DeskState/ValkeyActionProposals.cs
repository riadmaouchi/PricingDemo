using System.Text.Json;
using System.Text.Json.Serialization;
using StackExchange.Redis;
using TraderAgent.Entities;
using TraderAgent.UseCases;

namespace TraderAgent.Adapters.DeskState;

public sealed class ValkeyActionProposals(IConnectionMultiplexer valkey, TimeSpan retention) : IActionProposals
{
    public const int LatestShown = 50;

    private static readonly JsonSerializerOptions Written = new() { Converters = { new JsonStringEnumConverter() } };

    public static RedisKey KeyOf(string trader, Guid id) => $"desk:agent:proposals:{trader}:{id:N}";

    public static RedisKey LatestKeyOf(string trader) => $"desk:agent:proposals:{trader}";

    public async Task KeepAsync(ActionProposal proposal)
    {
        var latest = LatestKeyOf(proposal.Trader);
        var transaction = valkey.GetDatabase().CreateTransaction();
        _ = transaction.StringSetAsync(KeyOf(proposal.Trader, proposal.Id), JsonOf(proposal), retention);
        _ = transaction.SortedSetAddAsync(latest, proposal.Id.ToString("N"), proposal.ProposedAt.ToUnixTimeMilliseconds());
        _ = transaction.SortedSetRemoveRangeByRankAsync(latest, 0, -LatestShown - 1);
        _ = transaction.KeyExpireAsync(latest, retention);
        await transaction.ExecuteAsync();
    }

    public async Task<ActionProposal?> ReadAsync(string trader, Guid id) => ProposalOf(await valkey.GetDatabase().StringGetAsync(KeyOf(trader, id)));

    public async Task<IReadOnlyList<ActionProposal>> LatestAsync(string trader)
    {
        var database = valkey.GetDatabase();
        var ids = await database.SortedSetRangeByRankAsync(LatestKeyOf(trader), 0, LatestShown - 1, Order.Descending);
        var held = await database.StringGetAsync([.. ids.Select(id => KeyOf(trader, Guid.ParseExact(id.ToString(), "N")))]);
        return [.. held.Select(ProposalOf).OfType<ActionProposal>()];
    }

    public async Task<bool> ReplaceAsync(ActionProposal held, ActionProposal next)
    {
        var key = KeyOf(held.Trader, held.Id);
        var transaction = valkey.GetDatabase().CreateTransaction();
        transaction.AddCondition(Condition.StringEqual(key, JsonOf(held)));
        _ = transaction.StringSetAsync(key, JsonOf(next), retention);
        return await transaction.ExecuteAsync();
    }

    private static string JsonOf(ActionProposal proposal) => JsonSerializer.Serialize(proposal, Written);

    private static ActionProposal? ProposalOf(RedisValue json) => json.IsNull ? null : JsonSerializer.Deserialize<ActionProposal>(json.ToString(), Written);
}
