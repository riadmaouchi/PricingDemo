using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace HttpApiConventions;

public static class ApiSecurityHostBuilderExtensions
{
    public const string DefaultRateLimitingPolicy = "per-caller";
    private const int PermittedRequestsPerWindow = 200;
    private static readonly TimeSpan RateLimitingWindow = TimeSpan.FromSeconds(10);

    public static IHostApplicationBuilder AddApiSecurity(this IHostApplicationBuilder builder, IReadOnlyList<ApiScope> scopes)
    {
        var securityOptions = builder.Configuration.GetSection(ApiSecurityOptions.ConfigurationSectionName).Get<ApiSecurityOptions>() ?? new ApiSecurityOptions();
        builder.Services.AddSingleton(securityOptions);

        var clientDirectory = securityOptions.ClientDirectory;
        var authentication = builder.Services
            .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.Authority = securityOptions.Authority;
                options.MetadataAddress = securityOptions.MetadataAddress ?? string.Empty;
                options.Audience = securityOptions.Audience;
                options.RequireHttpsMetadata = securityOptions.RequireHttpsMetadata;
                options.MapInboundClaims = false;
                options.TokenValidationParameters.ValidateIssuer = true;
                options.TokenValidationParameters.ValidateAudience = true;
                options.TokenValidationParameters.ValidateLifetime = true;
                options.TokenValidationParameters.ClockSkew = TimeSpan.FromSeconds(30);
                if (securityOptions.ValidIssuers.Count > 0)
                {
                    options.TokenValidationParameters.ValidIssuers = securityOptions.ValidIssuers;
                }

                if (clientDirectory.IsDeclared)
                {
                    options.ForwardDefaultSelector = context => ClientDirectoryAuthentication.SchemeFor(context, clientDirectory);
                }
            });
        if (clientDirectory.IsDeclared)
        {
            authentication.AddClientDirectory(clientDirectory, securityOptions.RequireHttpsMetadata, scopes);
        }

        builder.Services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build())
            .AddScopePolicies(scopes);

        builder.Services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = WriteTooManyRequestsProblemAsync;
            options.AddPolicy(DefaultRateLimitingPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
                IdentifyCaller(context),
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = PermittedRequestsPerWindow,
                    Window = RateLimitingWindow,
                    QueueLimit = 0,
                }));
        });

        builder.Services.Configure<Microsoft.AspNetCore.Server.Kestrel.Core.KestrelServerOptions>(kestrel =>
        {
            kestrel.AddServerHeader = false;
            kestrel.Limits.MaxRequestBodySize = 1_048_576;
        });
        return builder;
    }

    public static WebApplication UseApiSecurity(this WebApplication app)
    {
        app.UseSecurityResponseHeaders();
        app.UseAuthentication();
        app.UseAuthorization();
        app.UseRateLimiter();
        return app;
    }

    private static void AddScopePolicies(this AuthorizationBuilder authorization, IReadOnlyList<ApiScope> scopes)
    {
        foreach (var scope in scopes)
        {
            authorization.AddPolicy(ScopeAuthorization.PolicyNameFor(scope), ScopeAuthorization.BuildPolicyRequiring(scope));
        }
    }

    private static string IdentifyCaller(HttpContext context) =>
        context.User.FindFirst("sub")?.Value
        ?? context.Connection.RemoteIpAddress?.ToString()
        ?? "anonymous";

    private static async ValueTask WriteTooManyRequestsProblemAsync(OnRejectedContext context, CancellationToken cancellationToken)
    {
        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
        {
            context.HttpContext.Response.Headers.RetryAfter = ((int)retryAfter.TotalSeconds).ToString(CultureInfo.InvariantCulture);
        }

        await Results.Problem(statusCode: StatusCodes.Status429TooManyRequests, title: "Too many requests").ExecuteAsync(context.HttpContext);
    }
}
