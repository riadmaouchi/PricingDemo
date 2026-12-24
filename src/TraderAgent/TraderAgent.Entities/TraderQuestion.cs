namespace TraderAgent.Entities;

public sealed record TraderQuestion
{
    public const int MostCharacters = 4_000;

    private TraderQuestion(string text) => Text = text;

    public string Text { get; }

    public static TraderQuestion? From(string? text) =>
        text?.Trim() is { Length: > 0 and <= MostCharacters } asked ? new TraderQuestion(asked) : null;
}
