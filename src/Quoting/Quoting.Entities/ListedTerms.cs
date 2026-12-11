using System.Globalization;

namespace Quoting.Entities;

public readonly record struct ListedTerms(QuotedRight Right, double Strike)
{
    public bool Describes(QuotedOption option) => option.Right == Right && (double)option.Strike == Strike;

    public override string ToString() => $"{Right} {Strike.ToString(CultureInfo.InvariantCulture)}";
}
