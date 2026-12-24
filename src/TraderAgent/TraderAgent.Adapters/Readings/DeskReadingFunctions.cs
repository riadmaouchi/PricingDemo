using System.ComponentModel;
using System.Reflection;
using Anthropic.Models.Messages;
using Microsoft.Extensions.AI;

namespace TraderAgent.Adapters.Readings;

public static class DeskReadingFunctions
{
    private static readonly Dictionary<string, object?> StrictArguments = new(StringComparer.Ordinal) { [nameof(Tool.Strict)] = true };

    public static IReadOnlyList<AIFunction> Over(DeskReadings readings) =>
    [
        .. typeof(DeskReadings)
            .GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
            .Select(method => (Method: method, method.GetCustomAttribute<DisplayNameAttribute>()?.DisplayName))
            .Where(reading => reading.DisplayName is not null)
            .OrderBy(reading => reading.DisplayName, StringComparer.Ordinal)
            .Select(reading => AIFunctionFactory.Create(reading.Method, readings, new AIFunctionFactoryOptions
            {
                Name = reading.DisplayName,
                AdditionalProperties = StrictArguments,
            })),
    ];
}
