using System.Globalization;
using System.Security.Cryptography;

namespace RequestHistory.Entities;

public sealed record DecisionLogFile(DateOnly Day, string Digest)
{
    public string RelativePath => $"{FolderOf(Day)}decisions-{Digest}.csv";

    public static DecisionLogFile Of(DateOnly day, ReadOnlySpan<byte> content) => new(day, Convert.ToHexStringLower(SHA256.HashData(content)));

    public static string FolderOf(DateOnly day) => string.Create(CultureInfo.InvariantCulture, $"day={day:yyyy-MM-dd}/");
}
