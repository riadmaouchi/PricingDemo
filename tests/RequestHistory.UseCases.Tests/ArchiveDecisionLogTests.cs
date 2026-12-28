using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Time.Testing;
using RequestHistory.Entities;

namespace RequestHistory.UseCases.Tests;

public sealed class ArchiveDecisionLogTests
{
    private static readonly DateTimeOffset Midnight = new(2026, 12, 27, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Yesterday = new(2026, 12, 26);

    private sealed class SettledRequestsForTests : IRequestArchive
    {
        public List<ArchivedRequest> Settled { get; } = [];

        public Task<bool> HasArchivedAsync(Guid requestId, CancellationToken cancellationToken) => Task.FromResult(Settled.Exists(request => request.RequestId == requestId));

        public Task ArchiveAsync(ArchivedRequest request, CancellationToken cancellationToken)
        {
            Settled.Add(request);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<ArchivedRequest>> BrowseAsync(RequestHistoryQuery query, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<ArchivedRequest>>(Settled);

        public async IAsyncEnumerable<ArchivedRequest> SettledBetweenAsync(DateTimeOffset from, DateTimeOffset before, [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await Task.Yield();
            foreach (var request in Settled.Where(request => request.SettledAt >= from && request.SettledAt < before))
            {
                yield return request;
            }
        }
    }

    private sealed class DecisionLogArchiveForTests : IDecisionLogArchive
    {
        public Dictionary<string, string> Files { get; } = [];

        public bool AnotherInstanceKeepsFirst { get; init; }

        public Task<IReadOnlyList<string>> PathsOfAsync(DateOnly day, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<string>>([.. Files.Keys.Where(path => path.StartsWith(DecisionLogFile.FolderOf(day), StringComparison.Ordinal))]);

        public Task<bool> KeepAsync(DecisionLogFile file, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
        {
            Files.Add(file.RelativePath, Encoding.UTF8.GetString(content.Span));
            return Task.FromResult(!AnotherInstanceKeepsFirst);
        }
    }

    private readonly SettledRequestsForTests requests = new();
    private readonly DecisionLogArchiveForTests archive = new();
    private readonly FakeTimeProvider clock = new(Midnight.AddHours(1));

    private static ArchivedRequest SettledAt(DateTimeOffset settledAt) =>
        new(Guid.NewGuid(), "client-1", "Call", [], 10m, settledAt.AddMinutes(-1), settledAt, RequestOutcome.Expired, null, null, [new ArchivedDecision(settledAt.AddSeconds(-1), "trader-1", "Withdrawn", "é")]);

    private Task<IReadOnlyList<ArchivedDecisionLog>> ArchiveAsync(int days) =>
        new ArchiveDecisionLog(new ExportDecisionAudit(requests), archive, clock).ArchiveFinishedDaysAsync(days, TestContext.Current.CancellationToken);

    [Fact]
    public async Task Each_finished_day_is_one_file_of_the_requests_settled_that_day_and_today_waits()
    {
        var first = SettledAt(Midnight.AddDays(-1));
        var last = SettledAt(Midnight.AddTicks(-1));
        requests.Settled.AddRange([SettledAt(Midnight.AddDays(-1).AddTicks(-1)), first, last, SettledAt(Midnight)]);

        var archived = await ArchiveAsync(1);

        var log = archived.ShouldHaveSingleItem();
        log.File.Day.ShouldBe(Yesterday);
        log.Outcome.ShouldBe(DecisionLogOutcome.Archived);
        var (path, content) = archive.Files.ShouldHaveSingleItem();
        content.ShouldBe(string.Concat(new[] { DecisionAudit.Header }.Concat(DecisionAudit.LinesOf(first)).Concat(DecisionAudit.LinesOf(last)).Select(line => $"{line}\n")));
        path.ShouldBe($"day=2026-12-26/decisions-{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(content)))}.csv");
    }

    [Fact]
    public async Task A_quiet_day_is_kept_with_its_header_alone_so_a_missing_day_shows()
    {
        var archived = await ArchiveAsync(3);

        archived.Select(log => log.File.Day).ShouldBe([Yesterday.AddDays(-2), Yesterday.AddDays(-1), Yesterday]);
        archive.Files.Values.ShouldBe(Enumerable.Repeat($"{DecisionAudit.Header}\n", 3));
    }

    [Fact]
    public async Task A_day_already_archived_is_not_written_again()
    {
        requests.Settled.Add(SettledAt(Midnight.AddHours(-1)));
        await ArchiveAsync(1);

        var again = await ArchiveAsync(1);

        again.ShouldHaveSingleItem().Outcome.ShouldBe(DecisionLogOutcome.AlreadyArchived);
        archive.Files.Count.ShouldBe(1);
    }

    [Fact]
    public async Task A_day_another_instance_archives_first_counts_as_already_archived()
    {
        var shared = new DecisionLogArchiveForTests { AnotherInstanceKeepsFirst = true };

        var archived = await new ArchiveDecisionLog(new ExportDecisionAudit(requests), shared, clock).ArchiveFinishedDaysAsync(1, TestContext.Current.CancellationToken);

        archived.ShouldHaveSingleItem().Outcome.ShouldBe(DecisionLogOutcome.AlreadyArchived);
    }

    [Fact]
    public async Task A_request_that_arrives_late_adds_a_file_beside_the_first_which_stays_as_it_was()
    {
        requests.Settled.Add(SettledAt(Midnight.AddHours(-1)));
        await ArchiveAsync(1);
        var (firstPath, firstContent) = archive.Files.ShouldHaveSingleItem();
        requests.Settled.Add(SettledAt(Midnight.AddMinutes(-1)));

        var completed = await ArchiveAsync(1);

        completed.ShouldHaveSingleItem().Outcome.ShouldBe(DecisionLogOutcome.Completed);
        archive.Files.Count.ShouldBe(2);
        archive.Files[firstPath].ShouldBe(firstContent);
    }
}
