using TraderAgent.Entities;

namespace TraderAgent.UseCases.Tests;

public sealed class TraderQuestionTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  \n ")]
    public void A_question_without_text_is_not_a_question(string? text) => TraderQuestion.From(text).ShouldBeNull();

    [Fact]
    public void A_question_is_kept_without_the_spaces_around_it() => TraderQuestion.From("  why? \n").ShouldNotBeNull().Text.ShouldBe("why?");

    [Fact]
    public void A_question_has_a_longest_length()
    {
        TraderQuestion.From(new string('a', TraderQuestion.MostCharacters)).ShouldNotBeNull();
        TraderQuestion.From(new string('a', TraderQuestion.MostCharacters + 1)).ShouldBeNull();
    }

    [Theory]
    [InlineData(99, false)]
    [InlineData(100, true)]
    [InlineData(101, true)]
    public void A_ceiling_is_reached_once_every_token_of_the_day_is_spent(long spent, bool reached) =>
        new DailyTokenCeiling(100).IsReachedBy(spent).ShouldBe(reached);

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void A_ceiling_without_tokens_is_refused(long tokens) => Should.Throw<ArgumentOutOfRangeException>(() => new DailyTokenCeiling(tokens));
}
