using System.ComponentModel;
using System.Reflection;
using Anthropic.Models.Messages;
using Microsoft.Extensions.AI;

namespace TraderAgent.Adapters.Readings;

public static class DeskReadingFunctions
{
    private static readonly Dictionary<string, object?> StrictArguments = new(StringComparer.Ordinal) { [nameof(Tool.Strict)] = true };

    public static IReadOnlyList<AIFunction> Over(params IReadOnlyList<object> sources) =>
    [
        .. sources
            .SelectMany(source => source.GetType()
                .GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
                .Select(method => (Source: source, Method: method, method.GetCustomAttribute<DisplayNameAttribute>()?.DisplayName)))
            .Where(reading => reading.DisplayName is not null)
            .OrderBy(reading => reading.DisplayName, StringComparer.Ordinal)
            .Select(reading => AIFunctionFactory.Create(reading.Method, reading.Source, new AIFunctionFactoryOptions
            {
                Name = reading.DisplayName,
                AdditionalProperties = StrictArguments,
            })),
    ];
}
