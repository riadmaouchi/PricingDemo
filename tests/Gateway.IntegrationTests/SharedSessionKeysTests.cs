using ContainerReadiness;
using DotNet.Testcontainers.Builders;
using Gateway.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Testcontainers.Redis;

namespace Gateway.IntegrationTests;

public sealed class SharedSessionKeysTests : IAsyncLifetime
{
    private static readonly string[] CookiePurposes = ["Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationMiddleware", "Cookies", "v2"];
    private readonly RedisContainer membershipStore = new RedisBuilder("valkey/valkey:8.1").WithWaitStrategy(Wait.ForUnixContainer().AddCustomWaitStrategy(new ValkeyAnswersPing())).Build();

    public async ValueTask InitializeAsync() => await membershipStore.StartAsync(TestContext.Current.CancellationToken);

    public async ValueTask DisposeAsync() => await membershipStore.DisposeAsync();

    private static IHost GatewayInstance(string? membershipConnectionString)
    {
        var builder = Host.CreateApplicationBuilder();
        if (membershipConnectionString is not null)
        {
            builder.Configuration[$"ConnectionStrings:{OrleansClusterMembership.ConnectionName}"] = membershipConnectionString;
            builder.AddKeyedRedisClient(OrleansClusterMembership.ConnectionName);
        }

        else
        {
            builder.Services.AddDataProtection().PersistKeysToFileSystem(Directory.CreateTempSubdirectory("gateway-pod-keys-"));
        }

        builder.ShareSessionKeysAcrossGatewayInstances(OrleansClusterMembership.ConnectionName);
        return builder.Build();
    }

    private static IDataProtector SessionCookieProtector(IHost gateway) =>
        gateway.Services.GetRequiredService<IDataProtectionProvider>().CreateProtector(CookiePurposes);

    [Fact]
    public void A_session_cookie_issued_by_one_gateway_pod_is_read_by_another()
    {
        using var firstPod = GatewayInstance(membershipStore.GetConnectionString());
        using var secondPod = GatewayInstance(membershipStore.GetConnectionString());

        var cookie = SessionCookieProtector(firstPod).Protect("trader session");

        SessionCookieProtector(secondPod).Unprotect(cookie).ShouldBe("trader session");
    }

    [Fact]
    public void A_restarted_gateway_pod_still_reads_the_cookies_issued_before_it_restarted()
    {
        string cookie;
        using (var beforeRestart = GatewayInstance(membershipStore.GetConnectionString()))
        {
            cookie = SessionCookieProtector(beforeRestart).Protect("trader session");
        }

        using var afterRestart = GatewayInstance(membershipStore.GetConnectionString());

        SessionCookieProtector(afterRestart).Unprotect(cookie).ShouldBe("trader session");
    }

    [Fact]
    public void Without_a_shared_key_ring_another_pod_rejects_the_cookie()
    {
        using var firstPod = GatewayInstance(membershipConnectionString: null);
        using var secondPod = GatewayInstance(membershipConnectionString: null);

        var cookie = SessionCookieProtector(firstPod).Protect("trader session");

        Should.Throw<System.Security.Cryptography.CryptographicException>(() => SessionCookieProtector(secondPod).Unprotect(cookie));
    }
}
