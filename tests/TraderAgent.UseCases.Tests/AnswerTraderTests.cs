using System.Runtime.CompilerServices;
using Microsoft.Extensions.Time.Testing;
using TraderAgent.Entities;

namespace TraderAgent.UseCases.Tests;

public sealed class AnswerTraderTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 24, 23, 59, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 24);
    private static readonly TraderQuestion Question = TraderQuestion.From("why did the bid move?")!;

    private readonly FakeTimeProvider time = new(Now);
    private readonly ScriptedAssistant assistant = new();
    private readonly KeptInMemory desk = new();

    private AnswerTrader Answering(long dailyTokens = 1_000, int modelCalls = 3) =>
        new(assistant, desk, desk, desk, new TraderAgentLimits(new DailyTokenCeiling(dailyTokens), modelCalls, TimeSpan.FromMinutes(3)), time);

    private static Task<List<AnswerStep>> AskAsync(AnswerTrader answering, string trader = "ada") =>
        answering.AskAsync(new AssistedTrader(trader, trader), Question, TestContext.Current.CancellationToken).ToListAsync(TestContext.Current.CancellationToken).AsTask();

    [Fact]
    public async Task The_answer_is_streamed_then_the_conversation_is_kept_for_the_day()
    {
        assistant.Script = async (turn, _) =>
        {
            (await turn.Budget.RefusalOfTheNextModelCallAsync()).ShouldBeNull();
            await turn.Budget.SpendAsync(40);
            return [new DeskRead("describe_spot"), new AnswerText("The spot fell."), new AssistantFinished(AnswerEnding.Answered, "after")];
        };
        desk.Conversations[("ada", Today)] = "before";

        var steps = await AskAsync(Answering());

        steps.ShouldBe([new DeskRead("describe_spot"), new AnswerText("The spot fell."), new AnswerEnded(AnswerEnding.Answered, 40)]);
        assistant.Turns.ShouldHaveSingleItem().Conversation.ShouldBe("before");
        desk.Conversations[("ada", Today)].ShouldBe("after");
        desk.Answering.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_trader_never_gets_the_conversation_of_another_trader()
    {
        desk.Conversations[("grace", Today)] = "of grace";

        await AskAsync(Answering());

        assistant.Turns.ShouldHaveSingleItem().Conversation.ShouldBeNull();
        desk.Conversations[("grace", Today)].ShouldBe("of grace");
    }

    [Theory]
    [InlineData(AnswerEnding.CutShort)]
    [InlineData(AnswerEnding.DeclinedByTheModel)]
    [InlineData(AnswerEnding.DailyTokensSpent)]
    public async Task An_answer_that_did_not_end_well_leaves_the_conversation_as_it_was(AnswerEnding ending)
    {
        assistant.Script = (_, _) => Task.FromResult<AnswerStep[]>([new AssistantFinished(ending, "half an answer")]);
        desk.Conversations[("ada", Today)] = "before";

        (await AskAsync(Answering())).ShouldBe([new AnswerEnded(ending, 0)]);

        desk.Conversations[("ada", Today)].ShouldBe("before");
    }

    [Fact]
    public async Task An_assistant_that_stops_without_saying_how_is_told_as_cut_short()
    {
        assistant.Script = (_, _) => Task.FromResult<AnswerStep[]>([new AnswerText("The")]);

        (await AskAsync(Answering())).ShouldBe([new AnswerText("The"), new AnswerEnded(AnswerEnding.CutShort, 0)]);
        desk.Conversations.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_second_question_of_the_same_trader_waits_for_the_first_answer_while_another_trader_is_served()
    {
        desk.Answering.Add("ada");

        (await AskAsync(Answering())).ShouldBe([new AnswerEnded(AnswerEnding.AlreadyAnswering, 0)]);
        assistant.Turns.ShouldBeEmpty();
        desk.Answering.ShouldBe(["ada"]);

        (await AskAsync(Answering(), "grace")).Last().ShouldBe(new AnswerEnded(AnswerEnding.Answered, 0));
    }

    [Fact]
    public async Task The_trader_is_held_longer_than_the_longest_answer_so_two_answers_never_overlap()
    {
        await AskAsync(Answering());

        desk.LongestHeld.ShouldBe(TimeSpan.FromSeconds(210));
    }

    [Fact]
    public async Task An_answer_longer_than_the_limit_is_stopped_and_frees_the_trader()
    {
        assistant.Script = async (_, cancellationToken) =>
        {
            var never = new TaskCompletionSource<AnswerStep[]>();
            await using var stop = cancellationToken.Register(() => never.TrySetCanceled(cancellationToken));
            time.Advance(TimeSpan.FromMinutes(3));
            return await never.Task;
        };

        (await AskAsync(Answering())).ShouldBe([new AnswerEnded(AnswerEnding.TooSlow, 0)]);
        desk.Answering.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_trader_who_leaves_stops_the_answer_and_is_free_to_ask_again()
    {
        using var presence = new CancellationTokenSource();
        Action leave = presence.Cancel;
        assistant.Script = (_, cancellationToken) =>
        {
            leave();
            return Task.FromCanceled<AnswerStep[]>(cancellationToken);
        };

        await Should.ThrowAsync<OperationCanceledException>(async () => await Answering().AskAsync(new AssistedTrader("ada", "ada"), Question, presence.Token).ToListAsync(TestContext.Current.CancellationToken));

        desk.Answering.ShouldBeEmpty();
        desk.Conversations.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_model_is_not_called_again_once_the_tokens_of_the_day_are_spent()
    {
        var refusals = await RefusalsOfAsync(Answering(dailyTokens: 100), tokensPerCall: 60);

        refusals.ShouldBe([null, null, AnswerEnding.DailyTokensSpent]);
        desk.Tokens[("ada", Today)].ShouldBe(120);
    }

    [Fact]
    public async Task The_model_is_called_a_limited_number_of_times_for_one_question()
    {
        var refusals = await RefusalsOfAsync(Answering(modelCalls: 2), tokensPerCall: 1);

        refusals.ShouldBe([null, null, AnswerEnding.TooManyReadings]);
    }

    [Fact]
    public async Task The_tokens_of_an_answer_that_crosses_midnight_stay_on_the_day_it_was_asked()
    {
        assistant.Script = async (turn, _) =>
        {
            time.Advance(TimeSpan.FromMinutes(2));
            await turn.Budget.SpendAsync(7);
            return [new AssistantFinished(AnswerEnding.Answered, "after")];
        };

        (await AskAsync(Answering())).ShouldBe([new AnswerEnded(AnswerEnding.Answered, 7)]);

        desk.Tokens.Keys.ShouldBe([("ada", Today)]);
        desk.Conversations.Keys.ShouldBe([("ada", Today)]);
    }

    private async Task<List<AnswerEnding?>> RefusalsOfAsync(AnswerTrader answering, long tokensPerCall)
    {
        List<AnswerEnding?> refusals = [];
        assistant.Script = async (turn, _) =>
        {
            for (var call = 0; call < 3; call++)
            {
                refusals.Add(await turn.Budget.RefusalOfTheNextModelCallAsync());
                if (refusals[^1] is null)
                {
                    await turn.Budget.SpendAsync(tokensPerCall);
                }
            }

            return [new AssistantFinished(refusals[^1]!.Value, null)];
        };
        await AskAsync(answering);
        return refusals;
    }

    private sealed class ScriptedAssistant : IDeskAssistant
    {
        public Func<AssistantTurn, CancellationToken, Task<AnswerStep[]>> Script { get; set; } =
            (_, _) => Task.FromResult<AnswerStep[]>([new AssistantFinished(AnswerEnding.Answered, "kept")]);

        public List<AssistantTurn> Turns { get; } = [];

        public async IAsyncEnumerable<AnswerStep> AnswerAsync(AssistantTurn turn, [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            Turns.Add(turn);
            foreach (var step in await Script(turn, cancellationToken))
            {
                yield return step;
            }
        }
    }

    private sealed class KeptInMemory : ITraderConversations, ITokenLedger, IAnswersInProgress
    {
        public Dictionary<(string Trader, DateOnly Day), string> Conversations { get; } = [];

        public Dictionary<(string Trader, DateOnly Day), long> Tokens { get; } = [];

        public HashSet<string> Answering { get; } = [];

        public TimeSpan LongestHeld { get; private set; }

        public Task<string?> ReadAsync(string trader, DateOnly day) => Task.FromResult(Conversations.GetValueOrDefault((trader, day)));

        public Task KeepAsync(string trader, DateOnly day, string conversation)
        {
            Conversations[(trader, day)] = conversation;
            return Task.CompletedTask;
        }

        public Task<long> SpentAsync(string trader, DateOnly day) => Task.FromResult(Tokens.GetValueOrDefault((trader, day)));

        public Task<long> SpendAsync(string trader, DateOnly day, long tokens) =>
            Task.FromResult(Tokens[(trader, day)] = Tokens.GetValueOrDefault((trader, day)) + tokens);

        public Task<IAsyncDisposable?> TryStartAsync(string trader, TimeSpan longest)
        {
            LongestHeld = longest;
            return Task.FromResult<IAsyncDisposable?>(Answering.Add(trader) ? new Freed(() => Answering.Remove(trader)) : null);
        }

        private sealed class Freed(Action free) : IAsyncDisposable
        {
            public ValueTask DisposeAsync()
            {
                free();
                return ValueTask.CompletedTask;
            }
        }
    }
}
