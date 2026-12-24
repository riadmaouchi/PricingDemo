using TraderAgent.Entities;

namespace TraderAgent.UseCases;

public sealed record TraderAgentLimits(DailyTokenCeiling DailyTokens, int MostModelCallsPerQuestion, TimeSpan LongestAnswer);
