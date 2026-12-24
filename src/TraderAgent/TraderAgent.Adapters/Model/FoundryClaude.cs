using Anthropic.Foundry;
using Anthropic.Helpers;
using Azure.Identity;
using Microsoft.Extensions.AI;

namespace TraderAgent.Adapters.Model;

public static class FoundryClaude
{
    private static readonly TimeSpan ConnectionLifetime = TimeSpan.FromMinutes(5);

    public static HttpClient LongAnswersHttpClient() =>
        new(new SocketsHttpHandler { PooledConnectionLifetime = ConnectionLifetime }) { Timeout = Timeout.InfiniteTimeSpan };

    public static IChatClient ChatClientFor(TraderAgentOptions options, HttpClient httpClient) =>
        new AnthropicFoundryClient(CredentialsOf(options))
        {
            HttpClient = httpClient,
            Handlers = string.IsNullOrWhiteSpace(options.RefusalFallbackModel)
                ? []
                : [new BetaRefusalFallbackHandler { Fallbacks = [new(options.RefusalFallbackModel)] }],
        }.Beta.AsIChatClient(options.Model, options.MostOutputTokensPerModelCall);

    private static IAnthropicFoundryCredentials CredentialsOf(TraderAgentOptions options) =>
        string.IsNullOrWhiteSpace(options.FoundryApiKey)
            ? new AnthropicFoundryIdentityTokenCredentials(new DefaultAzureCredential(), options.FoundryResource)
            : new AnthropicFoundryApiKeyCredentials(options.FoundryApiKey, options.FoundryResource);
}
