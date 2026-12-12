using System.Globalization;

namespace Quoting.Entities;

public readonly record struct ListedTerms(QuotedRight Right, double Strike)
{
    public bool Describes(QuotedOption option) => option.Right == Right && option.Strike == decimal.Round((decimal)Strike, 8);

    public override string ToString() => $"{Right} {Strike.ToString(CultureInfo.InvariantCulture)}";
}
