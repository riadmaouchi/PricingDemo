using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.SignalR;
using ServiceDefaults;

namespace Gateway.RequestLimits;

public sealed class DeskRequestLimitsOptions
{
    public int RequestsPerSecond { get; set; } = 50;

    public int RequestBurst { get; set; } = 100;

    public int HubInvocationsPerSecond { get; set; } = 20;

    public int HubInvocationBurst { get; set; } = 40;

    public long MaximumHubMessageBytes { get; set; } = 32 * 1024;
}

public static class DeskRequestLimits
{
    public const string ExemptKey = "exempt";

    public static string PartitionKeyOf(HttpContext context)
    {
        if (context.Request.Path.StartsWithSegments(ServiceDefaultsExtensions.LivenessEndpointPath)
            || context.Request.Path.StartsWithSegments(ServiceDefaultsExtensions.ReadinessEndpointPath))
        {
            return ExemptKey;
        }

        return context.User.FindFirst("sub")?.Value is { Length: > 0 } trader
            ? $"trader:{trader}"
            : $"address:{context.Connection.RemoteIpAddress?.ToString() ?? "unknown"}";
    }

    public static PartitionedRateLimiter<HttpContext> RequestLimiter(DeskRequestLimitsOptions limits) =>
        PartitionedRateLimiter.Create<HttpContext, string>(context => PartitionKeyOf(context) is var key && key == ExemptKey
            ? RateLimitPartition.GetNoLimiter(key)
            : RateLimitPartition.GetTokenBucketLimiter(key, _ => BucketOf(limits.RequestsPerSecond, limits.RequestBurst)));

    public static PartitionedRateLimiter<string> HubInvocationLimiter(DeskRequestLimitsOptions limits) =>
        PartitionedRateLimiter.Create<string, string>(key => RateLimitPartition.GetTokenBucketLimiter(key, _ => BucketOf(limits.HubInvocationsPerSecond, limits.HubInvocationBurst)));

    public static void AddDeskRequestLimits(this WebApplicationBuilder builder)
    {
        var limits = builder.Configuration.GetSection("Gateway:RequestLimits").Get<DeskRequestLimitsOptions>() ?? new DeskRequestLimitsOptions();
        builder.Services.AddSingleton(limits);
        builder.Services.AddSingleton(HubInvocationLimiter(limits));
        builder.Services.AddRateLimiter(options =>
        {
            options.GlobalLimiter = RequestLimiter(limits);
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = (rejection, _) =>
            {
                if (rejection.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                {
                    rejection.HttpContext.Response.Headers.RetryAfter = Math.Ceiling(retryAfter.TotalSeconds).ToString(CultureInfo.InvariantCulture);
                }

                return ValueTask.CompletedTask;
            };
        });
        builder.Services.AddSignalR(options =>
        {
            options.MaximumReceiveMessageSize = limits.MaximumHubMessageBytes;
            options.MaximumParallelInvocationsPerClient = 1;
            options.AddFilter<HubInvocationLimitFilter>();
        });
    }

    private static TokenBucketRateLimiterOptions BucketOf(int perSecond, int burst) =>
        new()
        {
            TokenLimit = burst,
            TokensPerPeriod = perSecond,
            ReplenishmentPeriod = TimeSpan.FromSeconds(1),
            QueueLimit = 0,
            AutoReplenishment = true,
        };
}

public sealed class HubInvocationLimitFilter(PartitionedRateLimiter<string> invocationLimiter, ISharedTokenBuckets? sharedBuckets = null, DeskRequestLimitsOptions? limits = null) : IHubFilter
{
    public async ValueTask<object?> InvokeMethodAsync(HubInvocationContext invocationContext, Func<HubInvocationContext, ValueTask<object?>> next)
    {
        var trader = invocationContext.Context.User?.FindFirst("sub")?.Value ?? invocationContext.Context.ConnectionId;
        if (sharedBuckets is not null && limits is not null
            && await sharedBuckets.TryTakeAsync($"hub:trader:{trader}", limits.HubInvocationsPerSecond, limits.HubInvocationBurst) == false)
        {
            throw new HubException("Too many requests from this desk; slow down.");
        }

        using var lease = await invocationLimiter.AcquireAsync($"trader:{trader}", 1, invocationContext.Context.ConnectionAborted);
        if (!lease.IsAcquired)
        {
            throw new HubException("Too many requests from this desk; slow down.");
        }

        return await next(invocationContext);
    }
}
