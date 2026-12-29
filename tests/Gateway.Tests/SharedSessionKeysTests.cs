using Gateway.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.DataProtection.StackExchangeRedis;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Gateway.Tests;

public sealed class SharedSessionKeysTests
{
    private static KeyManagementOptions KeysOfAGatewayConnectedTo(string? store)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:desk-state"] = store });
        builder.ShareSessionKeysAcrossGatewayInstances("desk-state");
        return builder.Build().Services.GetRequiredService<IOptions<KeyManagementOptions>>().Value;
    }

    [Fact]
    public void Gateways_with_a_store_keep_their_session_keys_in_it_so_any_of_them_reads_a_session() =>
        KeysOfAGatewayConnectedTo("valkey:6379").XmlRepository.ShouldBeOfType<RedisXmlRepository>();

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    public void A_gateway_without_a_store_keeps_its_own_keys(string? store) =>
        KeysOfAGatewayConnectedTo(store).XmlRepository.ShouldNotBeOfType<RedisXmlRepository>();
}
