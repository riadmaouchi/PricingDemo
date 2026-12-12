using Microsoft.AspNetCore.SignalR;
using StackExchange.Redis;

namespace Gateway.Authentication;

public interface IRevokedDeskSessions
{
    Task RevokeAsync(string subject, TimeSpan lifetime, CancellationToken cancellationToken);

    Task ForgetAsync(string subject, CancellationToken cancellationToken);

    Task<bool> IsRevokedAsync(string subject, CancellationToken cancellationToken);
}

public sealed class ValkeyRevokedDeskSessions(IConnectionMultiplexer valkey) : IRevokedDeskSessions
{
    private static RedisKey KeyOf(string subject) => $"desk:revoked-sessions:{subject}";

    public Task RevokeAsync(string subject, TimeSpan lifetime, CancellationToken cancellationToken) =>
        valkey.GetDatabase().StringSetAsync(KeyOf(subject), "revoked", lifetime);

    public Task ForgetAsync(string subject, CancellationToken cancellationToken) =>
        valkey.GetDatabase().KeyDeleteAsync(KeyOf(subject));

    public Task<bool> IsRevokedAsync(string subject, CancellationToken cancellationToken) =>
        valkey.GetDatabase().KeyExistsAsync(KeyOf(subject));
}

public sealed class RevokedSessionHubFilter(IRevokedDeskSessions revokedSessions) : IHubFilter
{
    public const string RevokedSession = "The session was revoked; sign in again.";

    public async ValueTask<object?> InvokeMethodAsync(HubInvocationContext invocationContext, Func<HubInvocationContext, ValueTask<object?>> next)
    {
        await RefuseRevokedAsync(invocationContext.Context);
        return await next(invocationContext);
    }

    public async Task OnConnectedAsync(HubLifetimeContext context, Func<HubLifetimeContext, Task> next)
    {
        await RefuseRevokedAsync(context.Context);
        await next(context);
    }

    private async Task RefuseRevokedAsync(HubCallerContext caller)
    {
        if (caller.User?.FindFirst("sub")?.Value is { } subject && await revokedSessions.IsRevokedAsync(subject, caller.ConnectionAborted))
        {
            caller.Abort();
            throw new HubException(RevokedSession);
        }
    }
}
