using System.Globalization;

namespace TraderAgent.Entities;

public readonly record struct FollowedChain(string UnderlyingSymbol, DateOnly ExpiryDate)
{
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{UnderlyingSymbol}:{ExpiryDate:yyyy-MM-dd}");
}

public sealed record TraderFocus(IReadOnlyList<FollowedChain> Chains, double EdgeThresholdInTicks)
{
    public const int MostChains = 13;
}
