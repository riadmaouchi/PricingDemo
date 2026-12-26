using Quoting.Adapters;
using Quoting.Grains;

namespace Pricing.Grains.Tests;

public sealed class LiveQuotingOptionsTests
{
    [Fact]
    public void A_backtest_quotes_with_the_same_defaults_and_the_same_settings_as_the_live_desk()
    {
        var live = new QuotingGrainOptions();
        var replayed = new LiveQuotingOptions();

        LiveQuotingOptions.ConfigurationSectionName.ShouldBe(QuotingGrainOptions.ConfigurationSectionName);
        foreach (var setting in typeof(LiveQuotingOptions).GetProperties())
        {
            typeof(QuotingGrainOptions).GetProperty(setting.Name).ShouldNotBeNull(setting.Name).GetValue(live).ShouldBe(setting.GetValue(replayed), setting.Name);
        }

        var quoting = replayed.ToLiveQuoting();
        (quoting.RiskLimits, quoting.GreekLimits).ShouldBe((live.RiskLimits, live.GreekLimits));
    }
}
