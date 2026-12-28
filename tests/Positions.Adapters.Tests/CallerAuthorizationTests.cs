using System.Globalization;
using System.Net;
using Grpc.Core;
using InternalServices;
using MarketHistory.Contracts.Grpc;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;

namespace Positions.Adapters.Tests;

public sealed class CallerAuthorizationTests
{
    private static async Task<(WebApplication Service, int Port)> ServiceKeepingWhoCalledAsync(List<string> authorizations)
    {
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions());
        builder.WebHost.UseKestrelCore().ConfigureKestrel(kestrel => kestrel.Listen(IPAddress.Loopback, 0, endpoint => endpoint.Protocols = HttpProtocols.Http2));
        var service = builder.Build();
        service.Run(context =>
        {
            authorizations.Add(context.Request.Headers.Authorization.ToString());
            context.Response.ContentType = "application/grpc";
            context.Response.AppendTrailer("grpc-status", "7");
            return Task.CompletedTask;
        });
        await service.StartAsync(TestContext.Current.CancellationToken);
        var address = service.Services.GetRequiredService<IServer>().Features.GetRequiredFeature<IServerAddressesFeature>().Addresses.First();
        return (service, new Uri(address).Port);
    }

    [Theory]
    [InlineData("http://127.0.0.1:{0}")]
    [InlineData("dns:///127.0.0.1:{0}")]
    public async Task Each_call_carries_the_authorization_of_the_person_who_asked_and_none_when_nobody_did(string address)
    {
        var authorizations = new List<string>();
        var (service, port) = await ServiceKeepingWhoCalledAsync(authorizations);
        await using var stopped = service;
        var asking = new Queue<string?>(["Bearer first-trader", "Bearer second-trader", null]);
        var services = new ServiceCollection().AddLogging();
        services.AddInternalServiceClientForTheCaller(
            new Uri(string.Format(CultureInfo.InvariantCulture, address, port)),
            _ => asking.Dequeue(),
            callInvoker => new MarketHistoryService.MarketHistoryServiceClient(callInvoker));
        await using var provider = services.BuildServiceProvider();
        var history = provider.GetRequiredService<MarketHistoryService.MarketHistoryServiceClient>();

        for (var call = 0; call < 3; call++)
        {
            await Should.ThrowAsync<RpcException>(() => history.ListOptionMidsAsync(new ListOptionMidsRequest(), cancellationToken: TestContext.Current.CancellationToken).ResponseAsync);
        }

        authorizations.ShouldBe(["Bearer first-trader", "Bearer second-trader", ""]);
    }
}
