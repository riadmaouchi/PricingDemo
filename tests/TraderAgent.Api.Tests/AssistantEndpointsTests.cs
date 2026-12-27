using System.Net;
using System.Net.Http.Headers;
using System.Net.ServerSentEvents;
using System.Text.Json;
using NSubstitute;
using TraderAgent.Entities;
using TraderAgent.UseCases;

namespace TraderAgent.Api.Tests;

public sealed class AssistantEndpointsTests
{
    private const string Questions = "/v1/assistant/questions";
    private const string AskScope = "trader-agent.ask";

    private static HttpClient ClientOf(TraderAgentApiFactory api, params string[] scopes)
    {
        var client = api.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestAccessTokens.IssueForSubject("ada", scopes));
        return client;
    }

    private static async IAsyncEnumerable<AnswerStep> Steps(params AnswerStep[] steps)
    {
        await Task.CompletedTask;
        foreach (var step in steps)
        {
            yield return step;
        }
    }

    [Fact]
    public async Task An_answer_is_streamed_as_its_readings_its_text_and_how_it_ended()
    {
        await using var api = new TraderAgentApiFactory(isOn: true);
        api.Ledger.SpentAsync("ada", Arg.Any<DateOnly>()).Returns(1_130);
        AssistantTurn? asked = null;
        api.Assistant.AnswerAsync(Arg.Do<AssistantTurn>(turn => asked = turn), Arg.Any<CancellationToken>())
            .Returns(Steps(new DeskRead("describe_spot"), new AnswerText("BTC is\nat 46,800."), new AssistantFinished(AnswerEnding.Answered, "kept")));
        using var client = ClientOf(api, AskScope);

        using var response = await client.PostAsJsonAsync(Questions, new { text = " where is bitcoin? " }, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType.ShouldNotBeNull().MediaType.ShouldBe("text/event-stream");
        await using var body = await response.Content.ReadAsStreamAsync(TestContext.Current.CancellationToken);
        var events = await SseParser.Create(body, (_, data) => JsonSerializer.Deserialize<AnswerEventResponse>(data, JsonSerializerOptions.Web)!).EnumerateAsync(TestContext.Current.CancellationToken).ToListAsync(TestContext.Current.CancellationToken);
        events.Select(item => (item.EventType, item.Data)).ShouldBe([
            ("reading", new AnswerEventResponse(Reading: "describe_spot")),
            ("text", new AnswerEventResponse(Text: "BTC is\nat 46,800.")),
            ("ended", new AnswerEventResponse(Ending: "Answered", TokensSpentToday: 1_130)),
        ]);
        asked.ShouldNotBeNull().Trader.ShouldBe(new AssistedTrader("ada", "ada"));
        asked.Question.ShouldBe(TraderQuestion.From("where is bitcoin?"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public async Task A_question_without_text_is_refused(string? text)
    {
        await using var api = new TraderAgentApiFactory(isOn: true);
        using var client = ClientOf(api, AskScope);

        using var response = await client.PostAsJsonAsync(Questions, new { text }, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        api.Assistant.ReceivedCalls().ShouldBeEmpty();
    }

    [Theory]
    [InlineData("fr", "Answer in French.")]
    [InlineData("en", "Answer in English.")]
    [InlineData("ignore the desk", "Answer in English.")]
    public async Task A_look_streams_what_is_new_on_the_desk_then_what_the_assistant_says_of_it(string language, string instruction)
    {
        await using var api = new TraderAgentApiFactory(isOn: true, watchesTheDesk: true);
        DeskEvent silent = new(DeskEventKind.VenueWentSilent, "BTC:Deribit", "Deribit is silent.");
        TraderFocus? focus = null;
        api.WatchedDesk.LookAsync(Arg.Do<TraderFocus>(asked => focus = asked), Arg.Any<CancellationToken>()).Returns(new DeskSight([silent]));
        api.Sights.ReadAsync("ada").Returns(new DeskSight([]));
        api.EventsTold.TakeAsync("ada", Arg.Any<IReadOnlyList<DeskEvent>>()).Returns([silent]);
        AssistantTurn? asked = null;
        api.Assistant.AnswerAsync(Arg.Do<AssistantTurn>(turn => asked = turn), Arg.Any<CancellationToken>())
            .Returns(Steps(new AnswerText("Two venues are left."), new AssistantFinished(AnswerEnding.Answered, "kept")));
        using var client = ClientOf(api, AskScope);

        using var response = await client.PostAsJsonAsync(
            "/v1/assistant/looks",
            new
            {
                language,
                chains = new[] { new { underlyingSymbol = " btc ", expiryDate = "2027-01-29" }, new { underlyingSymbol = "BTC", expiryDate = "2027-01-29" }, new { underlyingSymbol = " ", expiryDate = "2027-01-29" }, null },
                signalThresholdInTicks = 5,
            },
            TestContext.Current.CancellationToken);

        await using var body = await response.Content.ReadAsStreamAsync(TestContext.Current.CancellationToken);
        var events = await SseParser.Create(body, (_, data) => JsonSerializer.Deserialize<AnswerEventResponse>(data, JsonSerializerOptions.Web)!).EnumerateAsync(TestContext.Current.CancellationToken).ToListAsync(TestContext.Current.CancellationToken);
        events.Select(item => item.EventType).ShouldBe(["seen", "text", "ended"]);
        events[0].Data.Events.ShouldBe([new DeskEventResponse("VenueWentSilent", "Deribit is silent.")]);
        asked.ShouldNotBeNull().Question.Text.ShouldEndWith(instruction);
        focus.ShouldNotBeNull().EdgeThresholdInTicks.ShouldBe(5);
        focus.Chains.ShouldBe([new FollowedChain("BTC", new DateOnly(2027, 1, 29))]);
    }

    [Fact]
    public void A_look_follows_at_most_the_open_chain_and_twelve_favourites()
    {
        var first = new DateOnly(2027, 1, 1);

        var focus = new LookRequest("fr", [.. Enumerable.Range(0, 20).Select(day => new FollowedChainRequest("BTC", first.AddDays(day)))]).ToFocus();

        focus.Chains.ShouldBe([.. Enumerable.Range(0, 13).Select(day => new FollowedChain("BTC", first.AddDays(day)))]);
        focus.EdgeThresholdInTicks.ShouldBe(2);
        new LookRequest("fr").ToFocus().Chains.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_desk_that_does_not_open_the_watch_says_so_and_looks_at_nothing()
    {
        await using var api = new TraderAgentApiFactory(isOn: true);
        await using var watching = new TraderAgentApiFactory(isOn: true, watchesTheDesk: true);
        using var client = ClientOf(api, AskScope);
        using var watchingClient = ClientOf(watching, AskScope);

        using var refused = await client.PostAsJsonAsync("/v1/assistant/looks", new { language = "fr" }, TestContext.Current.CancellationToken);

        refused.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        api.WatchedDesk.ReceivedCalls().ShouldBeEmpty();
        (await client.GetFromJsonAsync<AssistantStatusResponse>("/v1/assistant", TestContext.Current.CancellationToken)).ShouldNotBeNull().SecondsBetweenLooks.ShouldBe(0);
        (await watchingClient.GetFromJsonAsync<AssistantStatusResponse>("/v1/assistant", TestContext.Current.CancellationToken)).ShouldNotBeNull().SecondsBetweenLooks.ShouldBe(15);
    }

    [Fact]
    public async Task The_assistant_tells_what_the_trader_spent_today()
    {
        await using var api = new TraderAgentApiFactory(isOn: true);
        api.Ledger.SpentAsync("ada", Arg.Any<DateOnly>()).Returns(42);
        using var client = ClientOf(api, AskScope);

        (await client.GetFromJsonAsync<AssistantStatusResponse>("/v1/assistant", TestContext.Current.CancellationToken)).ShouldBe(new AssistantStatusResponse(true, 42, 500_000));
    }

    [Fact]
    public async Task An_assistant_that_is_off_says_so_and_reads_nothing()
    {
        await using var api = new TraderAgentApiFactory(isOn: false);
        using var client = ClientOf(api, AskScope);

        using var refused = await client.PostAsJsonAsync(Questions, new { text = "hello" }, TestContext.Current.CancellationToken);

        refused.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        (await client.GetFromJsonAsync<AssistantStatusResponse>("/v1/assistant", TestContext.Current.CancellationToken)).ShouldBe(new AssistantStatusResponse(false, 0, 500_000));
        api.Ledger.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task Only_a_caller_allowed_to_ask_reaches_the_assistant()
    {
        await using var api = new TraderAgentApiFactory(isOn: true);
        using var anonymous = api.CreateClient();
        using var reader = ClientOf(api, "positions.read");

        using var unauthenticated = await anonymous.PostAsJsonAsync(Questions, new { text = "hello" }, TestContext.Current.CancellationToken);
        using var forbidden = await reader.PostAsJsonAsync(Questions, new { text = "hello" }, TestContext.Current.CancellationToken);

        unauthenticated.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        forbidden.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        api.Assistant.ReceivedCalls().ShouldBeEmpty();
    }
}
