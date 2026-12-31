using System.Text.Json;
using Gateway.Authentication;
using Microsoft.AspNetCore.Http;

namespace Gateway.Tests;

public sealed class RefusedCallsTests
{
    [Theory]
    [InlineData(StatusCodes.Status401Unauthorized, "Unauthorized")]
    [InlineData(StatusCodes.Status403Forbidden, "Forbidden")]
    public async Task A_refused_call_says_in_its_body_why_it_was_refused(int statusCode, string title)
    {
        using var body = new MemoryStream();
        var context = new DefaultHttpContext();
        context.Response.Body = body;

        await RefusedCalls.AnswerAsync(context, statusCode);

        context.Response.StatusCode.ShouldBe(statusCode);
        context.Response.ContentType.ShouldBe("application/problem+json");
        var problem = JsonSerializer.Deserialize<JsonElement>(body.ToArray());
        problem.GetProperty("status").GetInt32().ShouldBe(statusCode);
        problem.GetProperty("title").GetString().ShouldBe(title);
    }
}
