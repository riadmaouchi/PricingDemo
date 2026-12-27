namespace TraderAgent.Api;

public sealed record QuestionRequest(string? Text);

public sealed record LookRequest(string? Language);

public sealed record AssistantStatusResponse(bool IsOn, long TokensSpentToday, long DailyTokens, int SecondsBetweenLooks = 0);

public sealed record DeskEventResponse(string Kind, string Told);

public sealed record AnswerEventResponse(string? Text = null, string? Reading = null, string? Ending = null, long? TokensSpentToday = null, IReadOnlyList<DeskEventResponse>? Events = null);
