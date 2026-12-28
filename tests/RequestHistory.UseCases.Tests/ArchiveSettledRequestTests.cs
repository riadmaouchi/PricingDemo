using Microsoft.Extensions.DependencyInjection;
using RequestHistory.Entities;

namespace RequestHistory.UseCases.Tests;

public sealed class ArchiveSettledRequestTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 14, 0, 0, TimeSpan.Zero);

    private sealed class RequestArchiveForTests : IRequestArchive
    {
        private readonly Dictionary<Guid, ArchivedRequest> archived = [];

        public bool AnotherInstanceArchivesFirst { get; set; }

        public RequestHistoryQuery? LastQuery { get; private set; }

        public IReadOnlyCollection<ArchivedRequest> Archived => archived.Values;

        public Task<bool> HasArchivedAsync(Guid requestId, CancellationToken cancellationToken) => Task.FromResult(archived.ContainsKey(requestId));

        public Task ArchiveAsync(ArchivedRequest request, CancellationToken cancellationToken)
        {
            if (AnotherInstanceArchivesFirst)
            {
                archived[request.RequestId] = request;
                throw new RequestAlreadyArchivedException(request.RequestId);
            }

            archived.Add(request.RequestId, request);
            return Task.CompletedTask;
        }

        public async IAsyncEnumerable<ArchivedRequest> SettledBetweenAsync(DateTimeOffset from, DateTimeOffset before, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
        {
            foreach (var request in archived.Values.Where(request => request.SettledAt >= from && request.SettledAt < before).OrderBy(request => request.SettledAt))
            {
                await Task.Yield();
                yield return request;
            }
        }

        public Task<IReadOnlyList<ArchivedRequest>> BrowseAsync(RequestHistoryQuery query, CancellationToken cancellationToken)
        {
            LastQuery = query;
            return Task.FromResult<IReadOnlyList<ArchivedRequest>>([.. archived.Values]);
        }
    }

    private sealed class ContractMultipliersForTests : IContractMultipliers
    {
        public decimal Of(string underlyingSymbol) => underlyingSymbol == "SPX" ? 100m : 1m;
    }

    private static ArchivedRequest Request(RequestOutcome outcome = RequestOutcome.Cancelled) =>
        new(
            Guid.NewGuid(),
            "client-1",
            "Call",
            [new ArchivedLeg(Guid.NewGuid(), "BTC", new DateOnly(2026, 12, 25), 62_000m, "Call", 1, "Buy")],
            10m,
            Now.AddMinutes(-2),
            Now,
            outcome,
            null,
            null,
            [new ArchivedDecision(Now.AddMinutes(-2), "client-1", "Requested", "10"), new ArchivedDecision(Now, "client-1", "Cancelled", "")]);

    [Fact]
    public async Task The_settled_requests_of_one_underlying_are_read_for_a_period_of_at_most_a_month()
    {
        var archive = new RequestArchiveForTests();
        var request = Request();
        await archive.ArchiveAsync(request, TestContext.Current.CancellationToken);
        await archive.ArchiveAsync(Request() with { Legs = [request.Legs[0] with { UnderlyingSymbol = "ETH" }] }, TestContext.Current.CancellationToken);
        await archive.ArchiveAsync(Request() with { SettledAt = Now.AddMinutes(1) }, TestContext.Current.CancellationToken);
        var reading = new ReadSettledRequests(archive);

        (await reading.OfUnderlyingBetween(" btc ", Now, Now.AddMinutes(1), TestContext.Current.CancellationToken)!.ToArrayAsync(TestContext.Current.CancellationToken))
            .ShouldHaveSingleItem().ShouldBeSameAs(request);
        reading.OfUnderlyingBetween("BTC", Now, Now + ReadSettledRequests.LongestPeriod, TestContext.Current.CancellationToken).ShouldNotBeNull();
        reading.OfUnderlyingBetween("BTC", Now, Now + ReadSettledRequests.LongestPeriod + TimeSpan.FromTicks(1), TestContext.Current.CancellationToken).ShouldBeNull();
        reading.OfUnderlyingBetween("BTC", Now, Now, TestContext.Current.CancellationToken).ShouldBeNull();
        reading.OfUnderlyingBetween(" ", Now, Now.AddMinutes(1), TestContext.Current.CancellationToken).ShouldBeNull();
    }

    [Fact]
    public async Task The_profit_of_each_client_reads_the_requests_settled_in_the_period_with_their_multiplier()
    {
        var archive = new RequestArchiveForTests();
        var index = Request(RequestOutcome.Traded) with
        {
            Legs = [new ArchivedLeg(Guid.NewGuid(), "SPX", new DateOnly(2026, 12, 25), 7_000m, "Call", 1, "Buy")],
            Trade = new ArchivedTrade(Guid.NewGuid(), "Buy", 12m, 10m, -5m),
            MarkOuts = [new ArchivedMarkOut(60_000, 11m, 1m, Now)],
        };
        await archive.ArchiveAsync(index, TestContext.Current.CancellationToken);
        await archive.ArchiveAsync(index with { RequestId = Guid.NewGuid(), SettledAt = Now.AddMinutes(1) }, TestContext.Current.CancellationToken);

        (await new SummarizeClientProfits(archive, new ContractMultipliersForTests()).SummarizeAsync(Now, Now.AddMinutes(1), TestContext.Current.CancellationToken))
            .ShouldBe([new ClientProfit("client-1", 1, 1, 2_000m, -1_000m, 5_000m)]);
    }

    [Fact]
    public async Task A_settled_request_is_archived_once_however_often_it_is_delivered()
    {
        var archive = new RequestArchiveForTests();
        var archiving = new ArchiveSettledRequest(archive);
        var request = Request();

        (await archiving.ArchiveAsync(request, TestContext.Current.CancellationToken)).ShouldBe(ArchivingOutcome.Archived);
        (await archiving.ArchiveAsync(request, TestContext.Current.CancellationToken)).ShouldBe(ArchivingOutcome.AlreadyArchived);

        archive.Archived.ShouldHaveSingleItem().ShouldBe(request);
    }

    [Fact]
    public async Task A_request_another_instance_archived_meanwhile_is_already_archived_not_a_failure()
    {
        var archive = new RequestArchiveForTests { AnotherInstanceArchivesFirst = true };

        (await new ArchiveSettledRequest(archive).ArchiveAsync(Request(), TestContext.Current.CancellationToken)).ShouldBe(ArchivingOutcome.AlreadyArchived);
    }

    [Fact]
    public async Task Browsing_passes_the_normalised_query_to_the_archive()
    {
        var archive = new RequestArchiveForTests();

        await new BrowseRequestHistory(archive).BrowseAsync(RequestHistoryQuery.Of(" client-1 ", " btc ", Now.AddDays(-1), Now, 50), TestContext.Current.CancellationToken);

        archive.LastQuery.ShouldBe(new RequestHistoryQuery("client-1", "BTC", Now.AddDays(-1), Now, 50));
    }

    [Theory]
    [InlineData(null, RequestHistoryQuery.DefaultLimit)]
    [InlineData(0, 1)]
    [InlineData(-5, 1)]
    [InlineData(1, 1)]
    [InlineData(RequestHistoryQuery.MaximumLimit, RequestHistoryQuery.MaximumLimit)]
    [InlineData(RequestHistoryQuery.MaximumLimit + 1, RequestHistoryQuery.MaximumLimit)]
    public void A_query_returns_between_one_and_the_maximum_requests(int? asked, int expected) =>
        RequestHistoryQuery.Of(null, null, null, null, asked).Limit.ShouldBe(expected);

    [Fact]
    public void Blank_filters_mean_no_filter()
    {
        var query = RequestHistoryQuery.Of(" ", "", null, null, null);

        (query.ClientId, query.UnderlyingSymbol).ShouldBe((null, null));
    }

    [Theory]
    [InlineData("Accepted", RequestOutcome.Traded)]
    [InlineData("Cancelled", RequestOutcome.Cancelled)]
    [InlineData("Expired", RequestOutcome.Expired)]
    [InlineData("Rejected", RequestOutcome.Rejected)]
    public void A_settled_status_becomes_the_outcome_of_the_request(string status, RequestOutcome outcome) =>
        ArchivedRequest.OutcomeOf(status).ShouldBe(outcome);

    [Theory]
    [InlineData("Streaming")]
    [InlineData("Pulled")]
    public void An_open_status_is_not_a_settlement(string status) =>
        Should.Throw<ArgumentOutOfRangeException>(() => ArchivedRequest.OutcomeOf(status));

    [Fact]
    public void A_request_is_filed_under_the_underlying_of_its_first_leg()
    {
        Request().UnderlyingSymbol.ShouldBe("BTC");
        (Request() with { Legs = [] }).UnderlyingSymbol.ShouldBe(string.Empty);
    }

    [Theory]
    [InlineData(typeof(ArchiveSettledRequest))]
    [InlineData(typeof(BrowseRequestHistory))]
    public void Every_use_case_is_registered_once_per_request(Type useCase) =>
        new ServiceCollection().AddRequestHistoryUseCases()
            .ShouldContain(descriptor => descriptor.ServiceType == useCase && descriptor.Lifetime == ServiceLifetime.Scoped);

    [Fact]
    public async Task The_audit_lists_every_decision_then_the_settlement_of_each_request_settled_in_the_period_oldest_first()
    {
        var archive = new RequestArchiveForTests();
        var archiving = new ArchiveSettledRequest(archive);
        var cancelled = Request() with { SettledAt = Now.AddHours(-1) };
        var traded = Request(RequestOutcome.Traded) with { Trade = new ArchivedTrade(Guid.Parse("0193f1a2-0000-7000-8000-000000000001"), "Buy", 3_050.5m) };
        var tooLate = Request() with { SettledAt = Now.AddDays(1) };
        foreach (var request in new[] { traded, cancelled, tooLate })
        {
            await archiving.ArchiveAsync(request, TestContext.Current.CancellationToken);
        }

        var lines = await new ExportDecisionAudit(archive).LinesAsync(Now.AddDays(-1), Now.AddHours(1), TestContext.Current.CancellationToken).ToListAsync(TestContext.Current.CancellationToken);

        lines[0].ShouldBe(DecisionAudit.Header);
        lines.Count.ShouldBe(7);
        lines[1].ShouldStartWith($"{cancelled.RequestId},client-1,Call,BTC,10,");
        lines[3].ShouldEndWith($",Cancelled,{Now.AddHours(-1):O},,Settled,");
        lines[6].ShouldEndWith($",Traded,{Now:O},,Settled,Buy at 3050.5 (trade 0193f1a2-0000-7000-8000-000000000001)");
        lines.ShouldAllBe(line => !line.Contains(tooLate.RequestId.ToString(), StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("plain", "plain")]
    [InlineData("too large, sorry", "\"too large, sorry\"")]
    [InlineData("said \"no\"", "\"said \"\"no\"\"\"")]
    [InlineData("=HYPERLINK(\"x\")", "\"'=HYPERLINK(\"\"x\"\")\"")]
    [InlineData("+1", "'+1")]
    [InlineData("-1", "'-1")]
    [InlineData("@SUM(A1)", "'@SUM(A1)")]
    [InlineData("\tTab", "'\tTab")]
    [InlineData("line\nbreak", "\"line\nbreak\"")]
    [InlineData("", "")]
    public void A_cell_is_quoted_when_it_must_be_and_never_read_as_a_formula(string value, string cell) =>
        DecisionAudit.CellOf(value).ShouldBe(cell);

    [Fact]
    public void An_audit_period_runs_forward_for_at_most_31_days()
    {
        DecisionAudit.IsPeriod(Now, Now.AddDays(31)).ShouldBeTrue();
        DecisionAudit.IsPeriod(Now, Now.AddDays(31).AddTicks(1)).ShouldBeFalse();
        DecisionAudit.IsPeriod(Now, Now).ShouldBeFalse();
        DecisionAudit.IsPeriod(Now, Now.AddTicks(1)).ShouldBeTrue();
        DecisionAudit.IsPeriod(Now, Now.AddDays(-1)).ShouldBeFalse();
    }

    [Fact]
    public void A_rejected_request_settles_with_its_reason()
    {
        var rejected = Request(RequestOutcome.Rejected) with { RejectionReason = "too large" };

        DecisionAudit.LinesOf(rejected).Last().ShouldEndWith($",Rejected,{Now:O},,Settled,too large");
    }

    [Fact]
    public async Task The_desk_mark_out_sums_per_client_and_horizon_over_the_traded_requests_of_a_period_by_their_quantity()
    {
        var archive = new RequestArchiveForTests();
        var archiving = new ArchiveSettledRequest(archive);
        var trade = new ArchivedTrade(Guid.NewGuid(), "Buy", 3_615m);
        ArchivedMarkOut[] points = [new(1_000, 3_600m, 15m, Now.AddSeconds(1)), new(10_000, 3_620m, -5m, Now.AddSeconds(10))];
        await archiving.ArchiveAsync(Request(RequestOutcome.Traded) with { Trade = trade, MarkOuts = points }, TestContext.Current.CancellationToken);
        await archiving.ArchiveAsync(Request(RequestOutcome.Traded) with { Trade = trade, Quantity = 2m, MarkOuts = [points[0]] }, TestContext.Current.CancellationToken);
        await archiving.ArchiveAsync(Request(RequestOutcome.Traded) with { ClientId = "client-2", Trade = trade, MarkOuts = [points[1]] }, TestContext.Current.CancellationToken);
        await archiving.ArchiveAsync(Request() with { MarkOuts = points }, TestContext.Current.CancellationToken);
        await archiving.ArchiveAsync(Request(RequestOutcome.Traded) with { Trade = trade, SettledAt = Now.AddDays(-40), MarkOuts = points }, TestContext.Current.CancellationToken);

        var summary = await new SummarizeClientMarkOuts(archive, new ContractMultipliersForTests()).SummarizeAsync(Now.AddDays(-1), Now.AddSeconds(1), TestContext.Current.CancellationToken);

        summary.ShouldBe([
            new ClientMarkOut("client-1", 1_000, 2, (15m * 10m) + (15m * 2m)),
            new ClientMarkOut("client-1", 10_000, 1, -5m * 10m),
            new ClientMarkOut("client-2", 10_000, 1, -5m * 10m),
        ]);
    }

    [Fact]
    public async Task The_desk_mark_out_of_an_index_trade_counts_the_units_of_each_contract()
    {
        var archive = new RequestArchiveForTests();
        var archiving = new ArchiveSettledRequest(archive);
        var coin = Request(RequestOutcome.Traded) with { Trade = new ArchivedTrade(Guid.NewGuid(), "Buy", 90m), MarkOuts = [new(1_000, 88m, 2m, Now.AddSeconds(1))] };
        var index = coin with { RequestId = Guid.NewGuid(), Quantity = 3m, Legs = [coin.Legs[0] with { UnderlyingSymbol = "SPX" }] };
        await archiving.ArchiveAsync(coin, TestContext.Current.CancellationToken);
        await archiving.ArchiveAsync(index, TestContext.Current.CancellationToken);

        var summary = await new SummarizeClientMarkOuts(archive, new ContractMultipliersForTests()).SummarizeAsync(Now.AddDays(-1), Now.AddSeconds(1), TestContext.Current.CancellationToken);

        summary.ShouldBe([new ClientMarkOut("client-1", 1_000, 2, (2m * 10m) + (2m * 3m * 100m))]);
    }
}
