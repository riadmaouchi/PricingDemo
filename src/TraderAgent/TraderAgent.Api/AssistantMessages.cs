using TraderAgent.Entities;

namespace TraderAgent.Api;

public sealed record QuestionRequest(string? Text);

public sealed record FollowedChainRequest(string? UnderlyingSymbol, DateOnly ExpiryDate);

public sealed record LookRequest(string? Language, IReadOnlyList<FollowedChainRequest?>? Chains = null, double SignalThresholdInTicks = LookRequest.UsualSignalThresholdInTicks)
{
    public const double UsualSignalThresholdInTicks = 2;

    public TraderFocus ToFocus() =>
        new(
            [
                .. (Chains ?? [])
                    .Where(chain => !string.IsNullOrWhiteSpace(chain?.UnderlyingSymbol))
                    .Select(chain => new FollowedChain(chain!.UnderlyingSymbol!.Trim().ToUpperInvariant(), chain.ExpiryDate))
                    .Distinct()
                    .Take(TraderFocus.MostChains),
            ],
            SignalThresholdInTicks);
}

public sealed record AssistantStatusResponse(bool IsOn, long TokensSpentToday, long DailyTokens, int SecondsBetweenLooks = 0);

public sealed record DeskEventResponse(string Kind, string Told);

public sealed record AnswerEventResponse(string? Text = null, string? Reading = null, string? Ending = null, long? TokensSpentToday = null, IReadOnlyList<DeskEventResponse>? Events = null);
