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

    private sealed class DeskDecisionsForTests : IDeskDecisionArchive
    {
        public List<DeskDecision> Kept { get; } = [];

        public Task<bool> KeepAsync(DeskDecision decision, CancellationToken cancellationToken)
        {
            var isNew = !Kept.Exists(kept => kept.DecisionId == decision.DecisionId);
            if (isNew)
            {
                Kept.Add(decision);
            }

            return Task.FromResult(isNew);
        }

        public IAsyncEnumerable<DeskDecision> DecidedBetweenAsync(DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken) =>
            Kept.Where(decision => decision.DecidedAt >= from && decision.DecidedAt < before).ToAsyncEnumerable();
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
    private readonly DeskDecisionsForTests desk = new();
    private readonly DecisionLogArchiveForTests archive = new();
    private readonly FakeTimeProvider clock = new(Midnight.AddHours(1));

    private static ArchivedRequest SettledAt(DateTimeOffset settledAt) =>
        new(Guid.NewGuid(), "client-1", "Call", [], 10m, settledAt.AddMinutes(-1), settledAt, RequestOutcome.Expired, null, null, [new ArchivedDecision(settledAt.AddSeconds(-1), "trader-1", "Withdrawn", "é")]);

    private static IReadOnlyList<ArchivedDecisionLog> OfRequests(IReadOnlyList<ArchivedDecisionLog> archived) => [.. archived.Where(log => log.File.Subject == DecisionLogSubject.SettledRequests)];

    private IReadOnlyList<KeyValuePair<string, string>> FilesOfRequests() => [.. archive.Files.Where(file => file.Key.Contains("/decisions-", StringComparison.Ordinal))];

    private Task<IReadOnlyList<ArchivedDecisionLog>> ArchiveAsync(int days) =>
        new ArchiveDecisionLog(new ExportDecisionAudit(requests), new ExportDeskDecisions(desk), archive, clock).ArchiveFinishedDaysAsync(days, TestContext.Current.CancellationToken);

    [Fact]
    public async Task Each_finished_day_is_one_file_of_the_requests_settled_that_day_and_today_waits()
    {
        var first = SettledAt(Midnight.AddDays(-1));
        var last = SettledAt(Midnight.AddTicks(-1));
        requests.Settled.AddRange([SettledAt(Midnight.AddDays(-1).AddTicks(-1)), first, last, SettledAt(Midnight)]);

        var archived = await ArchiveAsync(1);

        var log = OfRequests(archived).ShouldHaveSingleItem();
        log.File.Day.ShouldBe(Yesterday);
        log.Outcome.ShouldBe(DecisionLogOutcome.Archived);
        var (path, content) = FilesOfRequests().ShouldHaveSingleItem();
        content.ShouldBe(string.Concat(new[] { DecisionAudit.Header }.Concat(DecisionAudit.LinesOf(first)).Concat(DecisionAudit.LinesOf(last)).Select(line => $"{line}\n")));
        path.ShouldBe($"day=2026-12-26/decisions-{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(content)))}.csv");
    }

    [Fact]
    public async Task A_quiet_day_is_kept_with_its_header_alone_so_a_missing_day_shows()
    {
        var archived = await ArchiveAsync(3);

        OfRequests(archived).Select(log => log.File.Day).ShouldBe([Yesterday.AddDays(-2), Yesterday.AddDays(-1), Yesterday]);
        archive.Files.Values.ShouldBe(Enumerable.Repeat(new[] { $"{DecisionAudit.Header}\n", $"{DeskDecision.Header}\n" }, 3).SelectMany(files => files));
    }

    [Fact]
    public async Task A_day_already_archived_is_not_written_again()
    {
        requests.Settled.Add(SettledAt(Midnight.AddHours(-1)));
        await ArchiveAsync(1);

        var again = await ArchiveAsync(1);

        again.ShouldAllBe(log => log.Outcome == DecisionLogOutcome.AlreadyArchived);
        archive.Files.Count.ShouldBe(2);
    }

    [Fact]
    public async Task A_day_another_instance_archives_first_counts_as_already_archived()
    {
        var shared = new DecisionLogArchiveForTests { AnotherInstanceKeepsFirst = true };

        var archived = await new ArchiveDecisionLog(new ExportDecisionAudit(requests), new ExportDeskDecisions(desk), shared, clock).ArchiveFinishedDaysAsync(1, TestContext.Current.CancellationToken);

        archived.ShouldAllBe(log => log.Outcome == DecisionLogOutcome.AlreadyArchived);
    }

    [Fact]
    public async Task A_request_that_arrives_late_adds_a_file_beside_the_first_which_stays_as_it_was()
    {
        requests.Settled.Add(SettledAt(Midnight.AddHours(-1)));
        await ArchiveAsync(1);
        var (firstPath, firstContent) = FilesOfRequests().ShouldHaveSingleItem();
        requests.Settled.Add(SettledAt(Midnight.AddMinutes(-1)));

        var completed = await ArchiveAsync(1);

        completed.Select(log => (log.File.Subject, log.Outcome)).ShouldBe([(DecisionLogSubject.SettledRequests, DecisionLogOutcome.Completed), (DecisionLogSubject.Desk, DecisionLogOutcome.AlreadyArchived)]);
        FilesOfRequests().Count.ShouldBe(2);
        archive.Files[firstPath].ShouldBe(firstContent);
    }

    private static DeskDecision Decided(DateTimeOffset at, string? underlyingSymbol = "BTC", DateOnly? expiryDate = null, string? reason = null) =>
        new(Guid.NewGuid(), at, "alice", "PricingParametersChanged", underlyingSymbol, expiryDate, "volatility 0.55", "volatility 0.65 forced", reason);

    [Fact]
    public async Task The_decisions_of_the_desk_of_a_day_are_a_file_of_their_own()
    {
        var first = Decided(Midnight.AddDays(-1), expiryDate: new DateOnly(2027, 1, 1), reason: "event, macro");
        var last = Decided(Midnight.AddTicks(-1), underlyingSymbol: null);
        desk.Kept.AddRange([Decided(Midnight.AddDays(-1).AddTicks(-1)), first, last, Decided(Midnight)]);

        await ArchiveAsync(1);

        var (path, content) = archive.Files.Single(file => file.Key.StartsWith("day=2026-12-26/desk-decisions-", StringComparison.Ordinal));
        content.ShouldBe(
            "decision_id,decided_at,decided_by,kind,underlying,expiry,before,after,reason\n"
            + $"{first.DecisionId},2026-12-26T00:00:00.0000000+00:00,alice,PricingParametersChanged,BTC,2027-01-01,volatility 0.55,volatility 0.65 forced,\"event, macro\"\n"
            + $"{last.DecisionId},2026-12-26T23:59:59.9999999+00:00,alice,PricingParametersChanged,,,volatility 0.55,volatility 0.65 forced,\n");
        path.ShouldEndWith($"{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(content)))}.csv");
    }

    [Fact]
    public async Task A_late_decision_of_the_desk_completes_its_own_file_only()
    {
        await ArchiveAsync(1);
        desk.Kept.Add(Decided(Midnight.AddMinutes(-1)));

        var completed = await ArchiveAsync(1);

        completed.Select(log => (log.File.Subject, log.Outcome)).ShouldBe([(DecisionLogSubject.SettledRequests, DecisionLogOutcome.AlreadyArchived), (DecisionLogSubject.Desk, DecisionLogOutcome.Completed)]);
    }

    [Fact]
    public async Task A_decision_received_twice_is_kept_once()
    {
        var archiving = new ArchiveDeskDecision(desk);
        var decision = Decided(Midnight);

        (await archiving.ArchiveAsync(decision, TestContext.Current.CancellationToken)).ShouldBe(ArchivingOutcome.Archived);
        (await archiving.ArchiveAsync(decision, TestContext.Current.CancellationToken)).ShouldBe(ArchivingOutcome.AlreadyArchived);
        desk.Kept.ShouldBe([decision]);
    }
}
