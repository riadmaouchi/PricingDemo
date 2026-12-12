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

        public Task<IReadOnlyList<ArchivedRequest>> BrowseAsync(RequestHistoryQuery query, CancellationToken cancellationToken)
        {
            LastQuery = query;
            return Task.FromResult<IReadOnlyList<ArchivedRequest>>([.. archived.Values]);
        }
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
}
