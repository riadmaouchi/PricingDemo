using System.Security.Claims;
using TokenLedger.Entities;

namespace TokenLedger.Api;

internal static class LedgerTexts
{
    public const int Longest = 200;

    public static Dictionary<string, string[]> RefusalsOf(IEnumerable<(string Field, string? Text)> texts) =>
        texts.Where(text => !IsText(text.Text)).ToDictionary(text => text.Field, text => new[] { $"{text.Field} has between 1 and {Longest} characters, without spaces around it." });

    public static string RequesterOf(ClaimsPrincipal user) =>
        user.FindFirst("preferred_username")?.Value ?? user.FindFirst("azp")?.Value ?? user.FindFirst("sub")?.Value ?? "unknown";

    public static LedgerPerson PersonOf(ClaimsPrincipal user) => new(user.FindFirst("sub")?.Value ?? RequesterOf(user), RequesterOf(user));

    private static bool IsText(string? text) => text is { Length: > 0 and <= Longest } && text.Trim() == text;
}
