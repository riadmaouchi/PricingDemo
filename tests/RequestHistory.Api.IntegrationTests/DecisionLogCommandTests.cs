using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RequestHistory.Adapters.DecisionLog;
using RequestHistory.Entities;
using RequestHistory.UseCases;

namespace RequestHistory.Api.IntegrationTests;

public sealed class DecisionLogCommandTests
{
    private const string Container = "https://audit.blob.core.windows.net/decision-log";

    private sealed class NoRequestSettled : IRequestArchive
    {
        public Task<bool> HasArchivedAsync(Guid requestId, CancellationToken cancellationToken) => Task.FromResult(false);

        public Task ArchiveAsync(ArchivedRequest request, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<IReadOnlyList<ArchivedRequest>> BrowseAsync(RequestHistoryQuery query, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<ArchivedRequest>>([]);

        public IAsyncEnumerable<ArchivedRequest> SettledBetweenAsync(DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken) => AsyncEnumerable.Empty<ArchivedRequest>();
    }

    private sealed class NoDeskDecision : IDeskDecisionArchive
    {
        public Task<bool> KeepAsync(DeskDecision decision, CancellationToken cancellationToken) => Task.FromResult(true);

        public IAsyncEnumerable<DeskDecision> DecidedBetweenAsync(DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken) => AsyncEnumerable.Empty<DeskDecision>();
    }

    private sealed class OneDayHeldWithOtherDecisions : IDecisionLogArchive
    {
        public List<DateOnly> DaysKept { get; } = [];

        public Task<IReadOnlyList<string>> PathsOfAsync(DateOnly day, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<string>>(DaysKept.Count == 0 ? [$"{DecisionLogFile.FolderOf(day)}decisions-another.csv"] : []);

        public Task<bool> KeepAsync(DecisionLogFile file, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
        {
            DaysKept.Add(file.Day);
            return Task.FromResult(true);
        }
    }

    private sealed class RecordedLogs : ILoggerProvider, ILogger
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = [];

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Entries.Add((logLevel, formatter(state, exception)));

        public void Dispose() => Entries.TrimExcess();
    }

    private static HostApplicationBuilder BuilderWith(params (string Key, string Value)[] settings)
    {
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.Configuration.AddInMemoryCollection(settings.Select(setting => KeyValuePair.Create($"RequestHistory:DecisionLog:{setting.Key}", (string?)setting.Value)));
        builder.Services.AddSingleton<TimeProvider>(TestClock.Current);
        builder.Services.AddRequestHistoryUseCases();
        builder.Services.AddScoped<IRequestArchive, NoRequestSettled>();
        builder.Services.AddScoped<IDeskDecisionArchive, NoDeskDecision>();
        builder.AddDecisionLogArchive();
        return builder;
    }

    [Fact]
    public void The_archive_runs_only_when_its_switch_is_given()
    {
        DecisionLogCommand.IsRequested(["--archive-decision-log"]).ShouldBeTrue();
        DecisionLogCommand.IsRequested(["--migrate-database"]).ShouldBeFalse();
    }

    [Fact]
    public void The_archive_writes_into_the_blob_container_it_is_given()
    {
        using var host = BuilderWith(("BlobContainer", Container)).Build();

        host.Services.GetRequiredService<IDecisionLogArchive>().ShouldBeOfType<BlobDecisionLogArchive>();
    }

    [Fact]
    public async Task Every_day_to_catch_up_is_archived_and_a_day_completed_by_a_second_file_is_a_warning()
    {
        var archive = new OneDayHeldWithOtherDecisions();
        using var logs = new RecordedLogs();
        var builder = BuilderWith(("BlobContainer", Container), ("DaysToCatchUp", "2"));
        builder.Services.AddSingleton<IDecisionLogArchive>(archive);
        builder.Logging.AddProvider(logs);
        using var host = builder.Build();

        await host.Services.ArchiveDecisionLogAsync(TestContext.Current.CancellationToken);

        archive.DaysKept.Distinct().Count().ShouldBe(2);
        var ends = logs.Entries.Where(entry => entry.Message.StartsWith("Decision log ", StringComparison.Ordinal)).Select(entry => (entry.Level, entry.Message.Split(' ')[^1]));
        ends.ShouldBe([(LogLevel.Warning, "Completed"), (LogLevel.Information, "Archived"), (LogLevel.Information, "Archived"), (LogLevel.Information, "Archived")]);
    }

    [Theory]
    [InlineData("DaysToCatchUp", "7", "names the blob container")]
    [InlineData("DaysToCatchUp", "0", "catches up at least one day")]
    public async Task The_archive_refuses_to_run_without_a_container_or_a_day_to_catch_up(string key, string value, string reason)
    {
        using var host = BuilderWith((key, value)).Build();

        var refusal = await Should.ThrowAsync<OptionsValidationException>(() => host.Services.ArchiveDecisionLogAsync(TestContext.Current.CancellationToken));

        refusal.Message.ShouldContain(reason);
    }
}
