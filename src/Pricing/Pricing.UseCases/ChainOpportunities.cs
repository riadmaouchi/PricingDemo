using Pricing.Entities;

namespace Pricing.UseCases;

public sealed record ChainOpportunities(IReadOnlyList<EdgeOpportunity> Edges, IReadOnlyList<CrossedOpportunity> CrossedMarkets)
{
    public const int MostOfEachKind = 5;

    public static readonly ChainOpportunities None = new([], []);
}

public readonly record struct EdgeOpportunity(Guid OptionId, double Strike, OptionRight Right, double FairValue, OptionEdge Edge);

public readonly record struct CrossedOpportunity(Guid OptionId, double Strike, OptionRight Right, CrossedMarket Market);
