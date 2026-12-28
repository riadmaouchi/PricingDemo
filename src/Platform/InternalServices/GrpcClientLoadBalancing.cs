using System.Diagnostics.CodeAnalysis;
using Duende.AccessTokenManagement;
using Grpc.Core;
using Grpc.Net.Client;
using Grpc.Net.Client.Balancer;
using Grpc.Net.Client.Configuration;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace InternalServices;

public static class GrpcClientLoadBalancing
{
    public const string DnsScheme = "dns";

    private const string AuthorizationHeader = "Authorization";

    private static readonly TimeSpan DnsRefreshInterval = TimeSpan.FromSeconds(30);

    private static readonly RetryPolicy TransientFailureRetry = new()
    {
        MaxAttempts = 4,
        InitialBackoff = TimeSpan.FromMilliseconds(200),
        MaxBackoff = TimeSpan.FromSeconds(2),
        BackoffMultiplier = 2,
        RetryableStatusCodes = { StatusCode.Unavailable },
    };

    public static IHostApplicationBuilder AddServiceAuthentication(this IHostApplicationBuilder builder, ClientCredentialsClientName serviceClientName, string defaultScope)
    {
        var authentication = builder.Configuration.GetSection(ServiceAuthenticationOptions.ConfigurationSectionName).Get<ServiceAuthenticationOptions>()
            ?? new ServiceAuthenticationOptions();
        builder.Services.AddSingleton<ResolverFactory>(new DnsResolverFactory(DnsRefreshInterval));
        builder.Services.AddDistributedMemoryCache();
        builder.Services.AddClientCredentialsTokenManagement()
            .AddClient(serviceClientName, client =>
            {
                client.TokenEndpoint = authentication.TokenEndpoint;
                client.ClientId = ClientId.Parse(string.IsNullOrWhiteSpace(authentication.ClientId) ? serviceClientName.ToString() : authentication.ClientId);
                client.ClientSecret = ClientSecret.Parse(authentication.ClientSecret);
                client.Scope = Scope.Parse(string.IsNullOrWhiteSpace(authentication.Scope) ? defaultScope : authentication.Scope);
            });
        return builder;
    }

    public static IServiceCollection AddInternalServiceClient<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TClient>(
        this IServiceCollection services, Uri address, ClientCredentialsClientName serviceClientName, Func<CallInvoker, TClient> createClient)
        where TClient : ClientBase<TClient>
    {
        if (address.Scheme != DnsScheme)
        {
            services.AddGrpcClient<TClient>(client => client.Address = address).AddClientCredentialsTokenHandler(serviceClientName);
            return services;
        }

        return services.AddClientBalancedAcrossReplicas(address, provider => ServiceToken(provider, serviceClientName), createClient);
    }

    public static IServiceCollection AddInternalServiceClientForTheCaller<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TClient>(
        this IServiceCollection services, Uri address, Func<IServiceProvider, string?> authorizationOfTheCaller, Func<CallInvoker, TClient> createClient)
        where TClient : ClientBase<TClient>
    {
        if (address.Scheme != DnsScheme)
        {
            services.AddGrpcClient<TClient>(client => client.Address = address)
                .ConfigureChannel(channel => channel.UnsafeUseInsecureChannelCallCredentials = true)
                .AddCallCredentials((_, metadata, provider) => AddAuthorization(metadata, authorizationOfTheCaller(provider)));
            return services;
        }

        services.AddSingleton<ResolverFactory>(new DnsResolverFactory(DnsRefreshInterval));
        return services.AddClientBalancedAcrossReplicas(
            address,
            provider => CallCredentials.FromInterceptor((_, metadata) => AddAuthorization(metadata, authorizationOfTheCaller(provider))),
            createClient);
    }

    private static Task AddAuthorization(Metadata metadata, string? authorization)
    {
        if (!string.IsNullOrEmpty(authorization))
        {
            metadata.Add(AuthorizationHeader, authorization);
        }

        return Task.CompletedTask;
    }

    private static IServiceCollection AddClientBalancedAcrossReplicas<TClient>(
        this IServiceCollection services, Uri address, Func<IServiceProvider, CallCredentials> credentials, Func<CallInvoker, TClient> createClient)
        where TClient : ClientBase<TClient>
    {
        services.AddKeyedSingleton(typeof(TClient), (provider, _) => ChannelBalancedAcrossReplicas(provider, address, credentials(provider)));
        services.AddSingleton(provider => createClient(provider.GetRequiredKeyedService<GrpcChannel>(typeof(TClient)).CreateCallInvoker()));
        return services;
    }

    private static CallCredentials ServiceToken(IServiceProvider provider, ClientCredentialsClientName serviceClientName) =>
        CallCredentials.FromInterceptor(async (call, metadata) =>
        {
            var token = await provider.GetRequiredService<IClientCredentialsTokenManager>()
                .GetAccessTokenAsync(serviceClientName, ct: call.CancellationToken)
                .GetToken();
            metadata.Add(AuthorizationHeader, $"Bearer {token.AccessToken}");
        });

    private static GrpcChannel ChannelBalancedAcrossReplicas(IServiceProvider provider, Uri address, CallCredentials credentials)
    {
        return GrpcChannel.ForAddress(address, new GrpcChannelOptions
        {
            HttpHandler = new SocketsHttpHandler
            {
                EnableMultipleHttp2Connections = true,
                PooledConnectionIdleTimeout = Timeout.InfiniteTimeSpan,
                KeepAlivePingDelay = TimeSpan.FromSeconds(60),
                KeepAlivePingTimeout = TimeSpan.FromSeconds(30),
            },
            Credentials = ChannelCredentials.Create(ChannelCredentials.Insecure, credentials),
            UnsafeUseInsecureChannelCallCredentials = true,
            ServiceProvider = provider,
            ServiceConfig = new ServiceConfig
            {
                LoadBalancingConfigs = { new RoundRobinConfig() },
                MethodConfigs = { new MethodConfig { Names = { MethodName.Default }, RetryPolicy = TransientFailureRetry } },
            },
        });
    }
}
