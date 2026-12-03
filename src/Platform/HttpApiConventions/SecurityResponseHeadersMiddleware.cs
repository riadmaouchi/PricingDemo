using Microsoft.AspNetCore.Builder;

namespace HttpApiConventions;

public static class SecurityResponseHeadersMiddleware
{
    public static IApplicationBuilder UseSecurityResponseHeaders(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            var headers = context.Response.Headers;
            headers.XContentTypeOptions = "nosniff";
            headers.XFrameOptions = "DENY";
            headers["Referrer-Policy"] = "no-referrer";
            headers["Cross-Origin-Resource-Policy"] = "same-origin";
            headers.CacheControl = "no-store";
            await next(context);
        });
}
