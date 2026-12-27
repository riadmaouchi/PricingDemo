using System.ComponentModel.DataAnnotations;
using System.Globalization;

namespace TraderAgent.Adapters;

[AttributeUsage(AttributeTargets.Property)]
public sealed class DurationRangeAttribute(string shortest, string longest) : ValidationAttribute("The field {0} must be between {1} and {2}.")
{
    private readonly TimeSpan shortestDuration = TimeSpan.Parse(shortest, CultureInfo.InvariantCulture);
    private readonly TimeSpan longestDuration = TimeSpan.Parse(longest, CultureInfo.InvariantCulture);

    public string Shortest => shortest;

    public string Longest => longest;

    public override bool IsValid(object? value) => value is TimeSpan duration && duration >= shortestDuration && duration <= longestDuration;

    public override string FormatErrorMessage(string name) => string.Format(CultureInfo.InvariantCulture, ErrorMessageString, name, Shortest, Longest);
}
