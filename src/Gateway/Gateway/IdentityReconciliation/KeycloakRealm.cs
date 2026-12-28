using System.Net;
using System.Text.Json.Nodes;

namespace Gateway.IdentityReconciliation;

public sealed class KeycloakRealm(HttpClient keycloak, string name)
{
    public async Task<bool> IsImportedAsync(CancellationToken cancellationToken) => await FindAsync(string.Empty, cancellationToken) is not null;

    public Task<JsonNode?> FindRoleAsync(string role, CancellationToken cancellationToken) => FindAsync($"/roles/{Uri.EscapeDataString(role)}", cancellationToken);

    public async Task<IReadOnlyDictionary<string, string>> ClientScopesAsync(CancellationToken cancellationToken) =>
        ScopeIdentifiersOf(await FindAsync("/client-scopes", cancellationToken));

    public async Task<IReadOnlyDictionary<string, string>> ScopesOfClientAsync(string clientIdentifier, ScopeAssignment assignment, CancellationToken cancellationToken) =>
        ScopeIdentifiersOf(await FindAsync($"/clients/{clientIdentifier}/{PathOf(assignment)}", cancellationToken));

    public async Task<JsonObject?> FindClientAsync(string clientId, CancellationToken cancellationToken) =>
        FirstOf(await FindAsync($"/clients?clientId={Uri.EscapeDataString(clientId)}", cancellationToken));

    public async Task<JsonObject?> FindUserAsync(string username, CancellationToken cancellationToken) =>
        FirstOf(await FindAsync($"/users?exact=true&username={Uri.EscapeDataString(username)}", cancellationToken));

    public Task AssignScopeAsync(string clientIdentifier, ScopeAssignment assignment, string scopeIdentifier, CancellationToken cancellationToken) =>
        TellAsync(HttpMethod.Put, $"/clients/{clientIdentifier}/{PathOf(assignment)}/{scopeIdentifier}", null, cancellationToken);

    public async Task<string> CreateAsync(string collection, JsonObject representation, CancellationToken cancellationToken)
    {
        using var answer = await SendAsync(HttpMethod.Post, $"/{collection}", representation, cancellationToken);
        return answer.Headers.Location?.Segments[^1] ?? throw new HttpRequestException($"Keycloak created an entry of {collection} without telling where.");
    }

    public Task PostAsync(string path, JsonNode body, CancellationToken cancellationToken) => TellAsync(HttpMethod.Post, path, body, cancellationToken);

    public Task ReplaceAsync(string path, JsonNode body, CancellationToken cancellationToken) => TellAsync(HttpMethod.Put, path, body, cancellationToken);

    public static string IdentifierOf(JsonNode representation) =>
        representation["id"]?.GetValue<string>() ?? throw new HttpRequestException("Keycloak described an entry without its identifier.");

    private static string PathOf(ScopeAssignment assignment) => assignment == ScopeAssignment.Default ? "default-client-scopes" : "optional-client-scopes";

    private static JsonObject? FirstOf(JsonNode? entries) => entries?.AsArray().FirstOrDefault()?.AsObject();

    private static Dictionary<string, string> ScopeIdentifiersOf(JsonNode? scopes) =>
        (scopes?.AsArray() ?? []).OfType<JsonNode>().ToDictionary(scope => scope["name"]?.GetValue<string>() ?? string.Empty, IdentifierOf, StringComparer.Ordinal);

    private async Task<JsonNode?> FindAsync(string path, CancellationToken cancellationToken)
    {
        using var answer = await keycloak.GetAsync(AddressOf(path), cancellationToken);
        if (answer.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        await RefuseAnyFailureAsync(answer, HttpMethod.Get, path, cancellationToken);
        return await answer.Content.ReadFromJsonAsync<JsonNode>(cancellationToken);
    }

    private async Task TellAsync(HttpMethod method, string path, JsonNode? body, CancellationToken cancellationToken)
    {
        using var answer = await SendAsync(method, path, body, cancellationToken);
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, JsonNode? body, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, AddressOf(path));
        request.Content = body is null ? null : JsonContent.Create(body);
        var answer = await keycloak.SendAsync(request, cancellationToken);
        await RefuseAnyFailureAsync(answer, method, path, cancellationToken);
        return answer;
    }

    private Uri AddressOf(string path) => new($"admin/realms/{Uri.EscapeDataString(name)}{path}", UriKind.Relative);

    private static async Task RefuseAnyFailureAsync(HttpResponseMessage answer, HttpMethod method, string path, CancellationToken cancellationToken)
    {
        if (!answer.IsSuccessStatusCode)
        {
            var reason = await answer.Content.ReadAsStringAsync(cancellationToken);
            throw new HttpRequestException($"Keycloak answered {(int)answer.StatusCode} to {method} {path}: {reason}", null, answer.StatusCode);
        }
    }
}

public enum ScopeAssignment
{
    Default,
    Optional,
}
