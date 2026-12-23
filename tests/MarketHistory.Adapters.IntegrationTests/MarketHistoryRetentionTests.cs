using MarketHistory.Adapters.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MarketHistory.Adapters.IntegrationTests;

[Collection(MarketHistoryDatabaseCollection.Name)]
public sealed class MarketHistoryRetentionTests(MarketHistoryDatabase database)
{
    [Fact]
    public async Task Each_hypertable_keeps_the_configured_days_and_a_new_setting_replaces_the_previous_one()
    {
        await using var context = database.NewContext();

        await MarketHistoryRetention.KeepDaysAsync(context, 30, TestContext.Current.CancellationToken);
        await MarketHistoryRetention.KeepDaysAsync(context, 400, TestContext.Current.CancellationToken);

        var policies = await context.Database
            .SqlQueryRaw<string>("SELECT hypertable_name || ' ' || (config ->> 'drop_after') AS \"Value\" FROM timescaledb_information.jobs WHERE proc_name = 'policy_retention' AND hypertable_schema = 'market_history' ORDER BY hypertable_name")
            .ToListAsync(TestContext.Current.CancellationToken);
        policies.ShouldBe(["option_quotes 400 days", "spot_ticks 400 days", "traded_seconds 400 days"]);
    }

    [Fact]
    public async Task A_history_kept_for_less_than_a_day_is_refused()
    {
        await using var context = database.NewContext();

        await Should.ThrowAsync<ArgumentOutOfRangeException>(() => MarketHistoryRetention.KeepDaysAsync(context, 0, TestContext.Current.CancellationToken));
    }
}
