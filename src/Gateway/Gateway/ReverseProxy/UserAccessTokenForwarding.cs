using System.Net.Http.Headers;
using Duende.AccessTokenManagement.OpenIdConnect;
using Gateway.Authentication;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Yarp.ReverseProxy.Transforms;
using Yarp.ReverseProxy.Transforms.Builder;

namespace Gateway.ReverseProxy;

public static partial class UserAccessTokenForwarding
{
    private const string UserAccessTokenItem = "pricing.user-access-token";

    public static void ForwardUserAccessToken(TransformBuilderContext transformContext) =>
        transformContext.AddRequestTransform(requestContext =>
        {
            requestContext.ProxyRequest.Headers.Remove("Cookie");
            if (requestContext.HttpContext.Items[UserAccessTokenItem] is string accessToken)
            {
                requestContext.ProxyRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            }

            return ValueTask.CompletedTask;
        });

    public static Task EndSessionWithoutUserAccessTokenAsync(HttpContext context, Func<Task> next) =>
        EndSessionWithoutUserAccessTokenAsync(context, next, ReadUserAccessTokenAsync);

    public static async Task EndSessionWithoutUserAccessTokenAsync(HttpContext context, Func<Task> next, Func<HttpContext, Task<string?>> readUserAccessToken)
    {
        if (await readUserAccessToken(context) is { Length: > 0 } accessToken)
        {
            context.Items[UserAccessTokenItem] = accessToken;
            await next();
            return;
        }

        LogSessionEnded(context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(UserAccessTokenForwarding)), context.User.FindFirst("sub")?.Value);
        await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        await RefusedCalls.AnswerAsync(context, StatusCodes.Status401Unauthorized);
    }

    private static async Task<string?> ReadUserAccessTokenAsync(HttpContext context)
    {
        var token = await context.GetUserAccessTokenAsync(ct: context.RequestAborted);
        return token.WasSuccessful(out var userToken) ? userToken.AccessToken.ToString() : null;
    }

    [LoggerMessage(EventId = 1, Level = LogLevel.Warning, Message = "The access token of {Subject} can no longer be renewed; the session is closed so the user signs in again")]
    private static partial void LogSessionEnded(ILogger logger, string? subject);
}
