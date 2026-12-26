using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Quoting.Entities;
using Quoting.UseCases;

namespace Quoting.Backtester.Tests;

public sealed class QuotingRulesStudyEndpointsTests
{
    private static readonly DateOnly Monday = new(2026, 12, 21);
    private static readonly DateTimeOffset Friday = new(2026, 12, 25, 9, 0, 0, TimeSpan.Zero);

    private readonly StudiesInMemory studies = new();

    private static QuotingRulesStudyRequest Request =>
        new(" btc ", Monday, Monday.AddDays(3), [new([new QuotingRuleRequest(1)]), new([new QuotingRuleRequest(4, ClientTier: "Gold")])], new Dictionary<string, string> { ["client"] = "Gold" }, 250);

    private async Task<HttpResponseMessage> SendAsync(Func<HttpClient, Task<HttpResponseMessage>> send, bool keepsStudies = true, string scope = "backtests.run")
    {
        await using var factory = new BacktesterFactory();
        await using var backtester = factory.WithWebHostBuilder(host => host.ConfigureTestServices(services =>
        {
            services.AddSingleton<TimeProvider>(new FakeTimeProvider(Friday));
            if (keepsStudies)
            {
                services.AddSingleton<IQuotingRulesStudies>(studies);
            }
        }));
        using var client = backtester.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestAccessTokens.IssueFor(scope));
        return await send(client);
    }

    private Task<HttpResponseMessage> AskAsync(QuotingRulesStudyRequest request, bool keepsStudies = true, string scope = "backtests.run") =>
        SendAsync(client => client.PostAsJsonAsync("/v1/quoting-rules-studies", request, TestContext.Current.CancellationToken), keepsStudies, scope);

    private Task<HttpResponseMessage> ReadAsync(string path, bool keepsStudies = true) =>
        SendAsync(client => client.GetAsync(new Uri($"/v1/quoting-rules-studies{path}", UriKind.Relative), TestContext.Current.CancellationToken), keepsStudies);

    private static async Task<T> BodyOf<T>(HttpResponseMessage response) where T : notnull =>
        await response.Content.ReadFromJsonAsync<T>(TestContext.Current.CancellationToken) ?? throw new InvalidOperationException("The answer has no body.");

    private static QuotingRulesStudy StudyOf(string trader, DateTimeOffset askedAt) =>
        new(Guid.CreateVersion7(askedAt), trader, askedAt, "BTC", Monday, Monday.AddDays(1), TimeSpan.Zero, ClientTiers.None, [new AutoPricingRules([new AutoPricingRule(null, 0m, 1, 0)])]);

    private static ReplayedRules Replayed(int requests, int trades, decimal edge) => ReplayedRules.Nothing with { Requests = requests, Trades = trades, EdgeInDollars = edge };

    [Fact]
    public async Task A_study_is_accepted_and_kept_for_the_trader_who_asked()
    {
        using var response = await AskAsync(Request);

        response.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        var accepted = await BodyOf<QuotingRulesStudyResponse>(response);
        response.Headers.Location.ShouldNotBeNull().ToString().ShouldBe($"/v1/quoting-rules-studies/{accepted.Id}");
        (accepted.UnderlyingSymbol, accepted.FirstDay, accepted.LastDay, accepted.IsFinished, accepted.Days.Count, accepted.Settings.Count).ShouldBe(("BTC", Monday, Monday.AddDays(3), false, 0, 2));
        var kept = (await studies.UnfinishedAsync()).ShouldHaveSingleItem();
        (kept.Id, kept.Trader, kept.AskedAt, kept.ClientReaction, kept.Tiers.TierOf("client")).ShouldBe((accepted.Id, "integration-trader", Friday, TimeSpan.FromMilliseconds(250), "Gold"));
        kept.Settings.SelectMany(setting => setting.Rules).Select(rule => (rule.HalfSpreadInTicks, rule.ClientTier)).ShouldBe([(1, null), (4, "Gold")]);
    }

    [Fact]
    public async Task A_study_repeats_the_rules_it_was_asked_so_they_are_known_after_a_reload()
    {
        var rule = new QuotingRuleRequest(4, 1, 2.5m, 3, 0.1, 0.9, "Gold", 5, 6, "BTC");

        using var response = await AskAsync(Request with { Settings = [new([rule])] });

        (await BodyOf<QuotingRulesStudyResponse>(response)).Settings.ShouldHaveSingleItem().Rules.ShouldBe([rule]);
    }

    [Fact]
    public async Task A_trader_has_one_unfinished_study_at_a_time()
    {
        await studies.KeepAsync(StudyOf("another-trader", Friday));
        using var first = await AskAsync(Request);
        using var second = await AskAsync(Request);

        (first.StatusCode, second.StatusCode).ShouldBe((HttpStatusCode.Accepted, HttpStatusCode.Conflict));
    }

    [Fact]
    public async Task One_finished_day_is_the_shortest_study()
    {
        using var yesterday = await AskAsync(Request with { FirstDay = Monday.AddDays(3) });

        yesterday.StatusCode.ShouldBe(HttpStatusCode.Accepted);
    }

    [Fact]
    public async Task A_study_tells_each_day_and_their_total_without_the_unanswered_ones()
    {
        var study = StudyOf("integration-trader", Friday);
        await studies.KeepAsync(study);
        await studies.KeepDayAsync(study.Id, new StudiedDay(Monday, 5, 1, 0, 2, [Replayed(4, 3, 12m)]));

        using var halfway = await ReadAsync($"/{study.Id}");
        await studies.KeepDayAsync(study.Id, StudiedDay.Unanswered(Monday.AddDays(1)));
        using var finished = await ReadAsync($"/{study.Id}");

        (await BodyOf<QuotingRulesStudyResponse>(halfway)).IsFinished.ShouldBeFalse();
        var report = await BodyOf<QuotingRulesStudyResponse>(finished);
        report.IsFinished.ShouldBeTrue();
        report.Days.Select(day => (day.Day, day.RecordedRequests, day.WithoutATrade, day.PartsTooBusyToReplay, day.IsUnanswered)).ShouldBe([(Monday, 5, 1, 2, false), (Monday.AddDays(1), 0, 0, 0, true)]);
        var total = report.Settings.ShouldHaveSingleItem().Total;
        (total.Trades, total.HitRatio, total.EdgeInDollars).ShouldBe((3, 0.75m, 12m));
    }

    [Fact]
    public async Task A_trader_reads_only_their_own_studies_newest_first()
    {
        var older = StudyOf("integration-trader", Friday.AddDays(-1));
        var newer = StudyOf("integration-trader", Friday);
        var foreign = StudyOf("another-trader", Friday);
        foreach (var study in new[] { older, newer, foreign })
        {
            await studies.KeepAsync(study);
        }

        using var latest = await ReadAsync("");
        using var notTheirs = await ReadAsync($"/{foreign.Id}");
        using var unknown = await ReadAsync($"/{Guid.NewGuid()}");

        (await BodyOf<QuotingRulesStudyResponse[]>(latest)).Select(study => study.Id).ShouldBe([newer.Id, older.Id]);
        (notTheirs.StatusCode, unknown.StatusCode).ShouldBe((HttpStatusCode.NotFound, HttpStatusCode.NotFound));
    }

    [Fact]
    public async Task Fourteen_finished_days_are_the_longest_study()
    {
        using var longest = await AskAsync(Request with { FirstDay = Monday.AddDays(-10) });
        using var tooLong = await AskAsync(Request with { FirstDay = Monday.AddDays(-11) });
        using var backwards = await AskAsync(Request with { LastDay = Monday.AddDays(-1) });
        using var unfinishedDay = await AskAsync(Request with { LastDay = Monday.AddDays(4) });
        using var withoutRules = await AskAsync(Request with { Settings = [new([])], UnderlyingSymbol = " " });

        longest.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        (await RefusedFieldsOf(tooLong)).ShouldBe([("lastDay", "A study lasts between 1 and 14 days.")]);
        (await RefusedFieldsOf(backwards)).ShouldBe([("lastDay", "A study lasts between 1 and 14 days.")]);
        (await RefusedFieldsOf(unfinishedDay)).ShouldBe([("lastDay", "The last day is over (UTC).")]);
        (await RefusedFieldsOf(withoutRules)).Select(refusal => refusal.Field).ShouldBe(["underlyingSymbol", "settings"], ignoreOrder: true);
    }

    private static async Task<(string Field, string? Reason)[]> RefusedFieldsOf(HttpResponseMessage response)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        return [.. (await BodyOf<JsonElement>(response)).GetProperty("errors").EnumerateObject().Select(field => (field.Name, field.Value[0].GetString()))];
    }

    [Fact]
    public async Task Without_a_store_or_the_scope_nothing_is_studied()
    {
        using var asked = await AskAsync(Request, keepsStudies: false);
        using var listed = await ReadAsync("", keepsStudies: false);
        using var read = await ReadAsync($"/{Guid.NewGuid()}", keepsStudies: false);
        using var forbidden = await AskAsync(Request, scope: "instruments.read");

        new[] { asked, listed, read }.ShouldAllBe(response => response.StatusCode == HttpStatusCode.ServiceUnavailable);
        forbidden.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }
}
