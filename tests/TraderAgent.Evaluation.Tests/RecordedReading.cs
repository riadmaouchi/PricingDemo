using System.Text.Json;
using Microsoft.Extensions.AI;
using NSubstitute;
using TraderAgent.Adapters.Readings;

namespace TraderAgent.Evaluation.Tests;

public sealed class RecordedReading(AIFunction reading, DeskMoment moment) : DelegatingAIFunction(reading)
{
    private static readonly string[] Subjects = ["underlyingSymbol", "expiryDate", "requestId"];

    public static IReadOnlyList<AIFunction> AllOf(DeskMoment moment) =>
    [
        .. DeskReadingFunctions
            .Over(
                new DeskReadings(Substitute.For<IGrainFactory>(), TestClock.Current),
                new MarketNewsReadings(Substitute.For<IHttpClientFactory>(), Substitute.For<ISignedInTrader>()),
                new PositionReadings(Substitute.For<IHttpClientFactory>(), Substitute.For<ISignedInTrader>()))
            .Select(reading => new RecordedReading(reading, moment)),
    ];

    protected override ValueTask<object?> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        var subjects = Subjects.Where(arguments.ContainsKey).Select(subject => arguments[subject]?.ToString()?.Trim() ?? "");
        return moment.ReadingOf(Name, subjects) is { } recorded
            ? ValueTask.FromResult<object?>(JsonSerializer.SerializeToElement(recorded, recorded.GetType(), JsonSerializerOptions))
            : throw new ReadingUnavailableException("The desk does not answer this reading now.");
    }
}
