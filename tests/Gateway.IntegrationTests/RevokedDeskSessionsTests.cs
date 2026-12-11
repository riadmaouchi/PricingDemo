using ContainerReadiness;
using DotNet.Testcontainers.Builders;
using Gateway.Authentication;
using StackExchange.Redis;
using Testcontainers.Redis;

namespace Gateway.IntegrationTests;

public sealed class RevokedDeskSessionsTests : IAsyncLifetime
{
    private readonly RedisContainer sharedStore = new RedisBuilder("valkey/valkey:8.1").WithWaitStrategy(Wait.ForUnixContainer().AddCustomWaitStrategy(new ValkeyAnswersPing())).Build();

    public async ValueTask InitializeAsync() => await sharedStore.StartAsync(TestContext.Current.CancellationToken);

    public async ValueTask DisposeAsync() => await sharedStore.DisposeAsync();

    [Fact]
    public async Task A_session_revoked_through_one_gateway_pod_is_refused_by_another_until_its_user_signs_in_again()
    {
        using var firstPodConnection = await ConnectionMultiplexer.ConnectAsync(sharedStore.GetConnectionString());
        using var secondPodConnection = await ConnectionMultiplexer.ConnectAsync(sharedStore.GetConnectionString());
        var firstPod = new ValkeyRevokedDeskSessions(firstPodConnection);
        var secondPod = new ValkeyRevokedDeskSessions(secondPodConnection);
        var cancellationToken = TestContext.Current.CancellationToken;

        await firstPod.RevokeAsync("ada", DeskRolesRefresh.SessionLifetime, cancellationToken);

        (await secondPod.IsRevokedAsync("ada", cancellationToken)).ShouldBeTrue();
        (await secondPod.IsRevokedAsync("grace", cancellationToken)).ShouldBeFalse();
        var remaining = await secondPodConnection.GetDatabase().KeyTimeToLiveAsync("desk:revoked-sessions:ada");
        remaining.ShouldNotBeNull().ShouldBeLessThanOrEqualTo(DeskRolesRefresh.SessionLifetime);

        await secondPod.ForgetAsync("ada", cancellationToken);

        (await firstPod.IsRevokedAsync("ada", cancellationToken)).ShouldBeFalse();
    }
}
