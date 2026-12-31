using System.Collections.Frozen;
using System.Diagnostics.Metrics;
using System.Text.RegularExpressions;

namespace Gateway.DeskExperience;

public sealed record BrowserFailure(string Kind, string Error, string? Place);

public sealed partial class BrowserFailureCounts
{
    public static readonly IReadOnlyList<string> Kinds = ["file", "screen", "script"];

    private readonly ILogger<BrowserFailureCounts> logger;
    private readonly long[] told = new long[Kinds.Count];

    public BrowserFailureCounts(IMeterFactory meterFactory, ILogger<BrowserFailureCounts> logger)
    {
        this.logger = logger;
        meterFactory.Create(DeskExperienceMetrics.MeterName).CreateObservableCounter(
            "desk.browser_failures",
            Observe,
            description: "Failures of the desk in the browsers of its users: a screen that stopped, a script error, a file that is gone");
    }

    public void Record(BrowserFailure failure)
    {
        Interlocked.Increment(ref told[Kinds.Index().First(kind => kind.Item == failure.Kind).Index]);
        LogFailure(logger, failure.Kind, failure.Error, failure.Place);
    }

    private IEnumerable<Measurement<long>> Observe() =>
        Kinds.Select((kind, position) => new Measurement<long>(Interlocked.Read(ref told[position]), new KeyValuePair<string, object?>("kind", kind)));

    [LoggerMessage(Level = LogLevel.Warning, Message = "The desk failed in a browser ({Kind}): {Error} at {Place}")]
    private static partial void LogFailure(ILogger logger, string kind, string error, string? place);
}

public static partial class BrowserFailureEndpoints
{
    public const string Path = "/bff/browser-failures";

    private static readonly FrozenSet<string> Kinds = BrowserFailureCounts.Kinds.ToFrozenSet(StringComparer.Ordinal);

    public static IEndpointRouteBuilder MapBrowserFailureEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost(Path, Record).RequireAuthorization();
        return endpoints;
    }

    public static IResult Record(BrowserFailureCounts counts, BrowserFailure? failure)
    {
        if (!IsValid(failure))
        {
            return TypedResults.BadRequest(
                $"A failure of kind {string.Join(", ", BrowserFailureCounts.Kinds)}, with the name of its error and the script, line and column it comes from when they are known.");
        }

        counts.Record(failure!);
        return TypedResults.NoContent();
    }

    public static bool IsValid(BrowserFailure? failure) =>
        failure is { Kind: not null, Error: not null }
        && Kinds.Contains(failure.Kind)
        && ErrorName().IsMatch(failure.Error)
        && (failure.Place is null || ScriptPlace().IsMatch(failure.Place));

    [GeneratedRegex(@"\A[A-Za-z]{1,60}\z")]
    private static partial Regex ErrorName();

    [GeneratedRegex(@"\A[\w.-]{1,100}\.js:[0-9]{1,7}:[0-9]{1,7}\z", RegexOptions.ECMAScript)]
    private static partial Regex ScriptPlace();
}
