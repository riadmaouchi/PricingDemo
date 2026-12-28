using Gateway.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Gateway.Tests.DeskExperience;

public sealed class AntiForgeryTests
{
    [Theory]
    [InlineData("/bff/web-vitals", false, 400)]
    [InlineData("/bff/web-vitals", true, 204)]
    [InlineData("/bff/screen-delays", false, 400)]
    [InlineData("/bff/clock", false, 400)]
    [InlineData("/bff/favourite-chains", false, 400)]
    [InlineData("/api/positions/", false, 400)]
    [InlineData("/api/positions/", true, 204)]
    [InlineData("/bff/logout", false, 400)]
    [InlineData("/", false, 204)]
    [InlineData("/hubs/option-chains", false, 204)]
    public async Task Desk_calls_that_change_or_read_trader_data_need_the_anti_forgery_header(string path, bool carriesTheHeader, int status)
    {
        var application = new ApplicationBuilder(new ServiceCollection().BuildServiceProvider());
        application.UseAntiForgeryHeaderOnApiCalls();
        application.Run(context =>
        {
            context.Response.StatusCode = StatusCodes.Status204NoContent;
            return Task.CompletedTask;
        });
        var context = new DefaultHttpContext();
        context.Request.Path = path;
        if (carriesTheHeader)
        {
            context.Request.Headers["X-CSRF"] = "1";
        }

        await application.Build()(context);

        context.Response.StatusCode.ShouldBe(status);
    }
}
