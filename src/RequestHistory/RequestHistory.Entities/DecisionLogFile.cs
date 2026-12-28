using System.Globalization;
using System.Security.Cryptography;

namespace RequestHistory.Entities;

public enum DecisionLogSubject
{
    SettledRequests,
    Desk,
}

public sealed record DecisionLogFile(DateOnly Day, string Digest, DecisionLogSubject Subject = DecisionLogSubject.SettledRequests)
{
    public string RelativePath => $"{PathStart}{Digest}.csv";

    private string PathStart => $"{FolderOf(Day)}{(Subject == DecisionLogSubject.Desk ? "desk-decisions-" : "decisions-")}";

    public static DecisionLogFile Of(DateOnly day, ReadOnlySpan<byte> content, DecisionLogSubject subject = DecisionLogSubject.SettledRequests) =>
        new(day, Convert.ToHexStringLower(SHA256.HashData(content)), subject);

    public static string FolderOf(DateOnly day) => string.Create(CultureInfo.InvariantCulture, $"day={day:yyyy-MM-dd}/");

    public bool IsBeside(string relativePath) => relativePath.StartsWith(PathStart, StringComparison.Ordinal);
}
