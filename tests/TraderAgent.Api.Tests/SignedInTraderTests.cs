using Microsoft.AspNetCore.Http;

namespace TraderAgent.Api.Tests;

public sealed class SignedInTraderTests
{
    [Theory]
    [InlineData("Bearer token-of-ada", "token-of-ada")]
    [InlineData("", null)]
    public void The_news_are_read_with_the_token_the_trader_asked_with(string authorization, string? token)
    {
        var request = new DefaultHttpContext();
        request.Request.Headers.Authorization = authorization;

        new SignedInTrader(new HttpContextAccessor { HttpContext = request }).AccessToken.ShouldBe(token);
        new SignedInTrader(new HttpContextAccessor { HttpContext = null }).AccessToken.ShouldBeNull();
    }
}
