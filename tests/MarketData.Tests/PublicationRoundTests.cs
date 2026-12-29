using MarketData.UseCases;

namespace MarketData.Tests;

public sealed class PublicationRoundTests
{
    [Fact]
    public async Task Once_the_broker_takes_the_first_message_the_others_leave_together_without_waiting_for_each_answer()
    {
        var sent = new List<string>();
        var answers = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        var round = PublicationRound.PublishAsync(["BTC", "ETH", "SOL"], message =>
        {
            sent.Add(message);
            return message == "BTC" ? ValueTask.FromResult(true) : new ValueTask<bool>(answers.Task);
        });

        sent.ShouldBe(["BTC", "ETH", "SOL"]);
        round.IsCompleted.ShouldBeFalse();
        answers.SetResult(true);
        (await round).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_broker_that_refuses_the_first_message_is_asked_once_and_every_message_stays()
    {
        var asked = 0;

        var refused = await PublicationRound.PublishAsync(["BTC", "ETH", "SOL"], _ =>
        {
            asked++;
            return ValueTask.FromResult(false);
        });

        asked.ShouldBe(1);
        refused.ShouldBe(["BTC", "ETH", "SOL"]);
    }

    [Fact]
    public async Task Only_the_messages_refused_later_in_the_round_stay_in_their_order()
    {
        var refused = await PublicationRound.PublishAsync(["BTC", "ETH", "SOL", "DOGE", "XRP"], message => ValueTask.FromResult(message is not ("ETH" or "DOGE")));

        refused.ShouldBe(["ETH", "DOGE"]);
    }

    [Fact]
    public async Task A_round_with_nothing_to_say_asks_the_broker_nothing() =>
        (await PublicationRound.PublishAsync(Array.Empty<string>(), _ => throw new InvalidOperationException("nothing to publish"))).ShouldBeEmpty();

    [Fact]
    public async Task A_failure_is_reported_once_every_message_already_sent_is_answered()
    {
        var answer = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        var round = PublicationRound.PublishAsync(["BTC", "ETH", "SOL"], message => message switch
        {
            "BTC" => ValueTask.FromResult(true),
            "ETH" => throw new InvalidOperationException("broker lost"),
            _ => new ValueTask<bool>(answer.Task),
        });

        round.IsCompleted.ShouldBeFalse();
        answer.SetResult(true);
        await Should.ThrowAsync<InvalidOperationException>(() => round);
    }
}
