using Microsoft.Extensions.Primitives;

namespace Gateway.Authentication;

public static class SameOriginHubConnections
{
    public const string HubsPath = "/hubs";

    public static void UseSameOriginHubConnections(this IApplicationBuilder app)
    {
        app.Use(async (context, next) =>
        {
            if (context.Request.Path.StartsWithSegments(HubsPath) && !IsFromTheDeskItself(context.Request.Headers.Origin, context.Request.Host))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }

            await next(context);
        });
    }

    public static bool IsFromTheDeskItself(StringValues origin, HostString host)
    {
        if (StringValues.IsNullOrEmpty(origin))
        {
            return true;
        }

        return origin.Count == 1
            && Uri.TryCreate(origin[0], UriKind.Absolute, out var originUri)
            && originUri.Scheme is "https" or "http"
            && host.HasValue
            && string.Equals(new HostString(originUri.Authority).Value, host.Value, StringComparison.OrdinalIgnoreCase);
    }
}
