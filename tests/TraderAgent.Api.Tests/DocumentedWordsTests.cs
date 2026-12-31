using System.Text.Json;
using TraderAgent.Entities;

namespace TraderAgent.Api.Tests;

public sealed class DocumentedWordsTests
{
    private static async Task<JsonElement> PropertyAsync(string schema, string property)
    {
        await using var api = new TraderAgentApiFactory(isOn: true);
        using var client = api.CreateClient();
        using var document = JsonDocument.Parse(await client.GetStringAsync("/openapi/v1.json", TestContext.Current.CancellationToken));
        return document.RootElement.GetProperty("components").GetProperty("schemas").GetProperty(schema).GetProperty("properties").GetProperty(property).Clone();
    }

    private static string?[] WordsOf(JsonElement described) => [.. described.GetProperty("enum").EnumerateArray().Select(word => word.GetString())];

    [Fact]
    public async Task A_text_written_from_an_enumeration_lists_its_words()
    {
        WordsOf(await PropertyAsync("ProposalResponse", "status")).ShouldBe(Enum.GetNames<ProposalStatus>());
    }

    [Fact]
    public async Task A_list_of_such_texts_lists_the_words_of_its_items()
    {
        var offered = await PropertyAsync("AssistantActionsResponse", "offeredActions");

        offered.TryGetProperty("enum", out _).ShouldBeFalse();
        WordsOf(offered.GetProperty("items")).ShouldBe(Enum.GetNames<DeskAction>());
    }

    [Fact]
    public async Task A_free_text_lists_none()
    {
        (await PropertyAsync("ProposalResponse", "why")).TryGetProperty("enum", out _).ShouldBeFalse();
    }
}
