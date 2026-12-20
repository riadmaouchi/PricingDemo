namespace Quoting.Entities;

public sealed record ClientTiers(IReadOnlyDictionary<string, string> TierByClient)
{
    public const int MaximumClients = 1_000;

    public static readonly ClientTiers None = new(new Dictionary<string, string>());

    public static bool IsTierName(string? tier) =>
        tier is null || (!string.IsNullOrWhiteSpace(tier) && tier.Length <= AutoPricingRule.MaximumTierLength && tier.Trim() == tier);

    public string? TierOf(string clientId) => TierByClient.TryGetValue(clientId, out var tier) ? tier : null;

    public ClientTiers With(string clientId, string? tier)
    {
        var tiers = new Dictionary<string, string>(TierByClient);
        if (tier is null)
        {
            tiers.Remove(clientId);
        }
        else
        {
            tiers[clientId] = tier;
        }

        return new ClientTiers(tiers);
    }

    public bool IsValid =>
        TierByClient.Count <= MaximumClients
        && TierByClient.All(entry => !string.IsNullOrWhiteSpace(entry.Key) && entry.Value is not null && IsTierName(entry.Value));
}
