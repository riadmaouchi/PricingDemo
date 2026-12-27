using System.Runtime.CompilerServices;
using Microsoft.Extensions.Time.Testing;
using TraderAgent.Entities;

namespace TraderAgent.UseCases.Tests;

public sealed class WatchDeskTests
{
    private static readonly AssistedTrader Ada = new("ada", "Ada");
    private static readonly TraderFocus Focus = new([], 2);
    private static readonly DeskEvent Opened = new(DeskEventKind.RequestOpened, "r1", "A client opened r1.");
    private static readonly DeskEvent Silent = new(DeskEventKind.VenueWentSilent, "BTC:Deribit", "Deribit is silent.");
    private static readonly DeskEvent Exposed = new(DeskEventKind.ExposureNearItsLimit, "vega", "The net vega is 4,100.");

    private readonly WatchedInMemory desk = new();
    private readonly AssistantThatListens assistant = new();
    private bool isAlreadyAnswering;

    private Task<List<AnswerStep>> LookAsync(params DeskEvent[]? holding)
    {
        desk.Sight = holding is null ? null : new DeskSight(holding);
        var nothing = new NothingKept(() => isAlreadyAnswering);
        var answering = new AnswerTrader(assistant, nothing, nothing, nothing, new TraderAgentLimits(new DailyTokenCeiling(1_000), 3, TimeSpan.FromMinutes(3)), new FakeTimeProvider());
        return new WatchDesk(desk, desk, desk, answering).LookAsync(Ada, Focus, "French", TestContext.Current.CancellationToken).ToListAsync(TestContext.Current.CancellationToken).AsTask();
    }

    [Fact]
    public async Task The_first_look_only_learns_what_holds_and_asks_the_model_nothing()
    {
        (await LookAsync(Opened, Exposed)).ShouldBeEmpty();

        assistant.Questions.ShouldBeEmpty();
        desk.Kept["ada"].Holding.ShouldBe([Opened, Exposed]);
        desk.Told.ShouldBeEmpty();
    }

    [Fact]
    public async Task What_is_new_since_the_last_look_is_told_the_most_serious_first_then_answered()
    {
        await LookAsync(Opened);

        var steps = await LookAsync(Opened with { Told = "r1 at another price" }, Silent, Exposed);

        steps[0].ShouldBeOfType<DeskEventsSeen>().Events.ShouldBe([Exposed, Silent]);
        steps[1..].ShouldBe([new AnswerText("Look at the vega."), new AnswerEnded(AnswerEnding.Answered, 0)]);
        assistant.Questions.ShouldHaveSingleItem().ShouldBe(
            """
            The trader asked nothing: the desk tells you what just happened.
            - The net vega is 4,100.
            - Deribit is silent.
            Read what you need on the desk, then say in at most three sentences what deserves the attention of the trader and why. Propose an action only if the readings support it. If nothing deserves attention, say so in one sentence. Answer in French.
            """);
    }

    [Fact]
    public async Task A_quiet_desk_costs_nothing()
    {
        await LookAsync(Opened, Silent);

        (await LookAsync(Silent)).ShouldBeEmpty();
        (await LookAsync(Silent)).ShouldBeEmpty();

        assistant.Questions.ShouldBeEmpty();
        desk.Takes.ShouldBe(0);
    }

    [Fact]
    public async Task An_event_already_told_or_beyond_the_hour_stays_silent()
    {
        await LookAsync();
        desk.Refuses = true;

        (await LookAsync(Silent)).ShouldBeEmpty();

        assistant.Questions.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_look_that_could_not_read_the_desk_forgets_nothing()
    {
        await LookAsync(Silent);

        (await LookAsync(null)).ShouldBeEmpty();
        (await LookAsync(Silent)).ShouldBeEmpty();
        (await LookAsync(Silent, Exposed)).ShouldNotBeEmpty();
    }

    [Fact]
    public async Task While_the_trader_is_being_answered_events_wait_for_the_next_look()
    {
        await LookAsync();
        isAlreadyAnswering = true;

        (await LookAsync(Silent)).ShouldBeEmpty();

        desk.Told.ShouldBeEmpty();
        isAlreadyAnswering = false;
        (await LookAsync(Silent))[0].ShouldBeOfType<DeskEventsSeen>().Events.ShouldBe([Silent]);
    }

    [Theory]
    [InlineData(10, false)]
    [InlineData(12, true)]
    public async Task A_burst_is_told_in_one_question_that_details_ten_events(int opened, bool isCut)
    {
        await LookAsync();

        await LookAsync([.. Enumerable.Range(0, opened).Select(number => new DeskEvent(DeskEventKind.RequestOpened, $"r{number}", $"A client opened r{number}."))]);

        var question = assistant.Questions.ShouldHaveSingleItem();
        question.Split("\n- A client opened").Length.ShouldBe(11);
        question.Contains("- and 2 more\n", StringComparison.Ordinal).ShouldBe(isCut);
        question.Contains(" more\n", StringComparison.Ordinal).ShouldBe(isCut);
    }

    private sealed class WatchedInMemory : IWatchedDesk, IDeskSights, IDeskEventsTold
    {
        public DeskSight? Sight { get; set; }

        public bool Refuses { get; set; }

        public int Takes { get; private set; }

        public Dictionary<string, DeskSight> Kept { get; } = [];

        public HashSet<string> Told { get; } = [];

        public Task<DeskSight?> LookAsync(TraderFocus focus, CancellationToken cancellationToken)
        {
            focus.ShouldBeSameAs(Focus);
            return Task.FromResult(Sight);
        }

        public Task<DeskSight?> ReadAsync(string trader) => Task.FromResult(Kept.GetValueOrDefault(trader));

        public Task KeepAsync(string trader, DeskSight sight)
        {
            Kept[trader] = sight;
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<DeskEvent>> TakeAsync(string trader, IReadOnlyList<DeskEvent> events)
        {
            Takes++;
            return Task.FromResult<IReadOnlyList<DeskEvent>>(Refuses ? [] : [.. events.Where(happened => Told.Add(happened.Key))]);
        }

        public Task GiveBackAsync(string trader, IReadOnlyList<DeskEvent> events)
        {
            Told.ExceptWith(events.Select(happened => happened.Key));
            return Task.CompletedTask;
        }
    }

    private sealed class AssistantThatListens : IDeskAssistant
    {
        public List<string> Questions { get; } = [];

        public async IAsyncEnumerable<AnswerStep> AnswerAsync(AssistantTurn turn, [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await Task.CompletedTask;
            Questions.Add(turn.Question.Text);
            yield return new AnswerText("Look at the vega.");
            yield return new AssistantFinished(AnswerEnding.Answered, "kept");
        }
    }

    private sealed class NothingKept(Func<bool> isAnswering) : ITraderConversations, ITokenLedger, IAnswersInProgress, IAsyncDisposable
    {
        public Task<string?> ReadAsync(string trader, DateOnly day) => Task.FromResult<string?>(null);

        public Task KeepAsync(string trader, DateOnly day, string conversation) => Task.CompletedTask;

        public Task<long> SpentAsync(string trader, DateOnly day) => Task.FromResult(0L);

        public Task<long> SpendAsync(string trader, DateOnly day, long tokens) => Task.FromResult(tokens);

        public Task<IAsyncDisposable?> TryStartAsync(string trader, TimeSpan longest) => Task.FromResult<IAsyncDisposable?>(isAnswering() ? null : this);

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
