using System.Net.Http.Headers;
using System.Text.Json.Nodes;

namespace Gateway.IdentityReconciliation;

public sealed class KeycloakAdministratorSession(DeskIdentitySettings settings, TimeProvider clock, HttpMessageHandler keycloak) : DelegatingHandler(keycloak)
{
    private static readonly TimeSpan RenewedAfter = TimeSpan.FromSeconds(30);

    private string? accessToken;
    private DateTimeOffset signedInAt;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (accessToken is null || clock.GetUtcNow() - signedInAt >= RenewedAfter)
        {
            await SignInAsync(cancellationToken);
        }

        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return await base.SendAsync(request, cancellationToken);
    }

    private async Task SignInAsync(CancellationToken cancellationToken)
    {
        using var credentials = new HttpRequestMessage(HttpMethod.Post, new Uri(settings.KeycloakUrl, "/realms/master/protocol/openid-connect/token"));
        credentials.Content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "password",
            ["client_id"] = "admin-cli",
            ["username"] = settings.Administrator,
            ["password"] = settings.AdministratorPassword,
        });
        using var answer = await base.SendAsync(credentials, cancellationToken);
        answer.EnsureSuccessStatusCode();
        var token = await answer.Content.ReadFromJsonAsync<JsonObject>(cancellationToken);
        accessToken = token?["access_token"]?.GetValue<string>() ?? throw new HttpRequestException("Keycloak signed the administrator in without an access token.");
        signedInAt = clock.GetUtcNow();
    }
}
