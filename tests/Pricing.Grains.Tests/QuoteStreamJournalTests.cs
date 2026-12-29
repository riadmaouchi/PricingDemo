using Quoting.Entities;
using Quoting.Grains;

namespace Pricing.Grains.Tests;

public sealed class QuoteStreamJournalTests
{
    private static readonly DateTimeOffset Start = new(2026, 11, 29, 9, 0, 0, TimeSpan.Zero);

    private static StreamDecision Decision(int second) => new(Start.AddSeconds(second), "trader-1", StreamDecisionKind.AutomaticPricingAdjusted, $"step {second}");

    [Fact]
    public void Only_the_decisions_recorded_since_the_last_write_are_appended()
    {
        var journaled = new List<StreamDecision> { Decision(0), Decision(1) };

        QuoteStreamJournal.AppendNewDecisions(journaled, [Decision(0), Decision(1), Decision(2), Decision(3)]);
        QuoteStreamJournal.AppendNewDecisions(journaled, [Decision(0), Decision(1), Decision(2), Decision(3)]);

        journaled.ShouldBe([Decision(0), Decision(1), Decision(2), Decision(3)]);
    }

    [Fact]
    public void A_full_history_drops_the_oldest_decision_after_the_request_like_the_request_itself()
    {
        var current = new List<StreamDecision>();
        var journaled = new List<StreamDecision>();
        for (var second = 0; second < RequestDecisions.KeptDecisions + 5; second++)
        {
            if (current.Count == RequestDecisions.KeptDecisions)
            {
                current.RemoveAt(1);
            }

            current.Add(Decision(second));
            if (second % 7 == 0)
            {
                QuoteStreamJournal.AppendNewDecisions(journaled, current);
            }
        }

        QuoteStreamJournal.AppendNewDecisions(journaled, current);

        journaled.ShouldBe(current);
        journaled.Count.ShouldBe(RequestDecisions.KeptDecisions);
        journaled[0].ShouldBe(Decision(0));
    }

    [Fact]
    public void Decisions_already_written_stay_as_they_were_once_the_last_of_them_is_found_in_the_request()
    {
        var journaled = new List<StreamDecision> { Decision(-5), Decision(0) };

        QuoteStreamJournal.AppendNewDecisions(journaled, [Decision(0), Decision(1)]);

        journaled.ShouldBe([Decision(-5), Decision(0), Decision(1)]);
    }

    [Fact]
    public void A_journal_that_no_longer_matches_the_request_is_rewritten()
    {
        var journaled = new List<StreamDecision> { Decision(40) };

        QuoteStreamJournal.AppendNewDecisions(journaled, [Decision(0), Decision(1)]);

        journaled.ShouldBe([Decision(0), Decision(1)]);
    }
}
