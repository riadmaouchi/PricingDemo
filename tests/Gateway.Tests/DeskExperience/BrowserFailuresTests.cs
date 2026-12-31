using System.Diagnostics.Metrics;
using Gateway.Authentication;
using Gateway.DeskExperience;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Gateway.Tests.DeskExperience;

public sealed class BrowserFailuresTests
{
    private const string Place = "ChainWorkspace-B1x_9.js:12:3456";

    [Theory]
    [InlineData("screen", "TypeError", Place, true)]
    [InlineData("script", "RangeError", null, true)]
    [InlineData("file", "Error", null, true)]
    [InlineData("unknown", "TypeError", Place, false)]
    [InlineData(null, "TypeError", Place, false)]
    [InlineData("screen", null, Place, false)]
    [InlineData("screen", "", Place, false)]
    [InlineData("screen", "a client: ada", Place, false)]
    [InlineData("screen", "TypeError\n", Place, false)]
    [InlineData("screen", "TypeError", "https://desk.test/chain?client=ada", false)]
    [InlineData("screen", "TypeError", "index.js:1", false)]
    [InlineData("screen", "TypeError", "index.js:1:2\nforged line", false)]
    public void A_failure_says_its_kind_its_error_and_its_place_and_nothing_else(string? kind, string? error, string? place, bool isValid) =>
        BrowserFailureEndpoints.IsValid(new BrowserFailure(kind!, error!, place)).ShouldBe(isValid);

    [Fact]
    public void An_empty_body_is_refused_with_what_is_expected() =>
        BrowserFailureEndpoints.Record(null!, null).ShouldBeOfType<BadRequest<string>>()
            .Value.ShouldBe("A failure of kind file, screen, script, with the name of its error and the script, line and column it comes from when they are known.");

    [Fact]
    public void Every_kind_is_counted_from_zero_and_each_failure_is_logged_with_its_place()
    {
        var meterFactory = new ServiceCollection().AddMetrics().BuildServiceProvider().GetRequiredService<IMeterFactory>();
        var logger = new LoggedLines();
        var counted = new Dictionary<string, long>();
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, subscribed) =>
        {
            if (ReferenceEquals(instrument.Meter.Scope, meterFactory) && instrument.Name == "desk.browser_failures")
            {
                subscribed.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<long>((_, value, tags, _) => counted[(string)tags[0].Value!] = value);
        listener.Start();
        var counts = new BrowserFailureCounts(meterFactory, logger);

        listener.RecordObservableInstruments();
        counted.ShouldBe(new Dictionary<string, long> { ["file"] = 0, ["screen"] = 0, ["script"] = 0 }, ignoreOrder: true);

        BrowserFailureEndpoints.Record(counts, new BrowserFailure("screen", "TypeError", Place)).ShouldBeOfType<NoContent>();
        BrowserFailureEndpoints.Record(counts, new BrowserFailure("screen", "RangeError", null)).ShouldBeOfType<NoContent>();
        BrowserFailureEndpoints.Record(counts, new BrowserFailure("elsewhere", "TypeError", Place)).ShouldBeOfType<BadRequest<string>>();

        listener.RecordObservableInstruments();
        counted.ShouldBe(new Dictionary<string, long> { ["file"] = 0, ["screen"] = 2, ["script"] = 0 }, ignoreOrder: true);
        logger.Lines.ShouldBe(
        [
            $"Warning: The desk failed in a browser (screen): TypeError at {Place}",
            "Warning: The desk failed in a browser (screen): RangeError at (null)",
        ]);
    }

    [Fact]
    public void Failures_are_a_desk_call_protected_against_forgery_and_never_redirected_to_sign_in() =>
        BackendForFrontendAuthentication.IsCalledByTheDesk(new PathString(BrowserFailureEndpoints.Path)).ShouldBeTrue();

    private sealed class LoggedLines : ILogger<BrowserFailureCounts>
    {
        public List<string> Lines { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Lines.Add($"{logLevel}: {formatter(state, exception)}");
    }
}
