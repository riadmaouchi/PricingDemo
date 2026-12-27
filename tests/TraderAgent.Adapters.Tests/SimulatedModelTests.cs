using Microsoft.Extensions.AI;
using TraderAgent.Adapters.Model;

namespace TraderAgent.Adapters.Tests;

public sealed class SimulatedModelTests : IDisposable
{
    private readonly SimulatedModel model = new();
    private readonly ChatOptions options = new() { Tools = [AIFunctionFactory.Create((string underlyingSymbol) => underlyingSymbol, "describe_spot"), AIFunctionFactory.Create(() => 1, "describe_desk")] };

    public void Dispose() => model.Dispose();

    private Task<ChatResponse> AnswerToAsync(ChatMessage latest) =>
        model.GetResponseAsync([new ChatMessage(ChatRole.User, "describe_desk"), latest], options, TestContext.Current.CancellationToken);

    [Theory]
    [InlineData("""[2026-12-28T15:00:00Z] describe_spot {"underlyingSymbol":"BTC"}""", "describe_spot", "BTC")]
    [InlineData("describe_spot\n{\"underlyingSymbol\":\n\"ETH\"} ", "describe_spot", "ETH")]
    [InlineData("describe_desk", "describe_desk", null)]
    public async Task A_question_naming_a_tool_calls_it_with_its_arguments(string question, string tool, string? underlyingSymbol)
    {
        var response = await AnswerToAsync(new ChatMessage(ChatRole.User, question));

        response.FinishReason.ShouldBe(ChatFinishReason.ToolCalls);
        var call = response.Messages.ShouldHaveSingleItem().Contents.ShouldHaveSingleItem().ShouldBeOfType<FunctionCallContent>();
        call.Name.ShouldBe(tool);
        call.Arguments.ShouldNotBeNull().Select(argument => (argument.Key, argument.Value?.ToString())).ShouldBe(underlyingSymbol is null ? [] : [("underlyingSymbol", underlyingSymbol)]);
    }

    [Theory]
    [InlineData("why did the bid move?")]
    [InlineData("propose_pull {}")]
    [InlineData("describe_spot {underlyingSymbol}")]
    public async Task Any_other_question_is_answered_by_how_to_ask_and_the_tools_offered(string question)
    {
        var response = await AnswerToAsync(new ChatMessage(ChatRole.User, question));

        response.FinishReason.ShouldBe(ChatFinishReason.Stop);
        response.Text.ShouldContain("Simulated model");
        response.Text.ShouldEndWith("Tools: describe_spot, describe_desk.");
    }

    [Fact]
    public async Task What_the_desk_answered_is_told_as_it_is()
    {
        var response = await AnswerToAsync(new ChatMessage(ChatRole.Tool, [new FunctionResultContent("call", "spot 46,800")]));

        response.FinishReason.ShouldBe(ChatFinishReason.Stop);
        response.Text.ShouldBe("Simulated model, no real one was asked. The desk answered: spot 46,800");
    }

    [Fact]
    public void It_says_it_is_simulated()
    {
        model.GetService(typeof(ChatClientMetadata)).ShouldBeOfType<ChatClientMetadata>().DefaultModelId.ShouldBe("simulated");
        model.GetService(typeof(SimulatedModel)).ShouldBe(model);
        model.GetService(typeof(string)).ShouldBeNull();
        model.GetService(typeof(SimulatedModel), "another").ShouldBeNull();
    }
}
