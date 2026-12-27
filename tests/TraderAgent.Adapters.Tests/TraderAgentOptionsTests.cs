using System.ComponentModel.DataAnnotations;
using System.Reflection;

namespace TraderAgent.Adapters.Tests;

public sealed class TraderAgentOptionsTests
{
    private static string[] RefusedBy(TraderAgentOptions options)
    {
        List<ValidationResult> refusals = [];
        Validator.TryValidateObject(options, new ValidationContext(options), refusals, validateAllProperties: true);
        return [.. refusals.Select(refusal => refusal.ErrorMessage!)];
    }

    [Fact]
    public void A_duration_is_accepted_up_to_its_bounds_and_refused_beyond()
    {
        RefusedBy(new TraderAgentOptions { LongestAnswer = TimeSpan.FromSeconds(10) }).ShouldBeEmpty();
        RefusedBy(new TraderAgentOptions { LongestAnswer = TimeSpan.FromMinutes(15) }).ShouldBeEmpty();
        RefusedBy(new TraderAgentOptions { LongestAnswer = TimeSpan.FromMilliseconds(9_999) }).ShouldBe(["The field LongestAnswer must be between 00:00:10 and 00:15:00."]);
        RefusedBy(new TraderAgentOptions { LongestAnswer = TimeSpan.FromSeconds(901) }).ShouldBe(["The field LongestAnswer must be between 00:00:10 and 00:15:00."]);
        new DurationRangeAttribute("00:00:10", "00:15:00").IsValid("00:01:00").ShouldBeFalse();
    }

    [Fact]
    public void The_watched_share_of_a_limit_is_accepted_up_to_its_bounds_and_refused_beyond()
    {
        RefusedBy(new TraderAgentOptions { WatchedShareOfALimit = 0.1m }).ShouldBeEmpty();
        RefusedBy(new TraderAgentOptions { WatchedShareOfALimit = 1m }).ShouldBeEmpty();
        RefusedBy(new TraderAgentOptions { WatchedShareOfALimit = 0.09m }).ShouldHaveSingleItem().ShouldContain(nameof(TraderAgentOptions.WatchedShareOfALimit));
        RefusedBy(new TraderAgentOptions { WatchedShareOfALimit = 1.01m }).ShouldHaveSingleItem().ShouldContain(nameof(TraderAgentOptions.WatchedShareOfALimit));
    }

    [Fact]
    public void Every_duration_is_bounded_and_its_default_is_within_its_bounds()
    {
        var durations = typeof(TraderAgentOptions).GetProperties().Where(property => property.PropertyType == typeof(TimeSpan)).ToArray();

        durations.ShouldNotBeEmpty();
        durations.ShouldAllBe(duration => duration.IsDefined(typeof(DurationRangeAttribute)));
        RefusedBy(new TraderAgentOptions()).ShouldBeEmpty();
    }
}
