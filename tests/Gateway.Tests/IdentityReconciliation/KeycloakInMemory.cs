using System.Net;
using System.Text.Json.Nodes;
using System.Web;

namespace Gateway.Tests.IdentityReconciliation;

internal sealed class KeycloakInMemory : HttpMessageHandler
{
    private const string RealmPath = "/admin/realms/pricing";

    private readonly Dictionary<string, JsonObject> entries = new(StringComparer.Ordinal);
    private int identifiers;

    public int AnswersBeforeItIsUp { get; set; }

    public int ReadingsBeforeTheRealmIsImported { get; set; }

    public int SignIns { get; private set; }

    public List<string> Changes { get; } = [];

    public HashSet<string> UserAgents { get; } = [];

    public Dictionary<string, SortedSet<string>> ScopesOfClients { get; } = new(StringComparer.Ordinal);

    public Dictionary<string, SortedSet<string>> RolesOf { get; } = new(StringComparer.Ordinal);

    public JsonObject? ImportedAccounts { get; private set; }

    public string Add(string collection, JsonObject representation)
    {
        var identifier = $"{collection}-{++identifiers}";
        representation["id"] = identifier;
        entries[$"{collection}/{identifier}"] = representation;
        return identifier;
    }

    public JsonObject? Entry(string collection, string naming, string name) =>
        In(collection).SingleOrDefault(entry => entry[naming]!.GetValue<string>() == name);

    public IEnumerable<string> Names(string collection, string naming) => In(collection).Select(entry => entry[naming]!.GetValue<string>());

    public void Assign(string clientId, string assignment, string scope) => Set(ScopesOfClients, $"{clientId} {assignment}").Add(scope);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        UserAgents.Add(request.Headers.UserAgent.ToString());
        if (AnswersBeforeItIsUp > 0)
        {
            AnswersBeforeItIsUp--;
            return Answer(HttpStatusCode.ServiceUnavailable);
        }

        var path = request.RequestUri!.AbsolutePath;
        if (path == "/realms/master/protocol/openid-connect/token")
        {
            var form = HttpUtility.ParseQueryString(await request.Content!.ReadAsStringAsync(cancellationToken));
            var isAdministrator = form["username"] == "platform-admin" && form["password"] == "administrator-password" && form["client_id"] == "admin-cli" && form["grant_type"] == "password";
            return isAdministrator ? Answer(HttpStatusCode.OK, new JsonObject { ["access_token"] = $"token-{++SignIns}" }) : Answer(HttpStatusCode.Unauthorized);
        }

        if (request.Headers.Authorization?.ToString() != $"Bearer token-{SignIns}")
        {
            return Answer(HttpStatusCode.Unauthorized);
        }

        if (!path.StartsWith(RealmPath, StringComparison.Ordinal))
        {
            return Answer(HttpStatusCode.NotFound);
        }

        var body = request.Content is null ? null : await request.Content.ReadFromJsonAsync<JsonNode>(cancellationToken);
        var parts = path[RealmPath.Length..].Split('/', StringSplitOptions.RemoveEmptyEntries);
        return request.Method == HttpMethod.Get ? Read(parts, HttpUtility.ParseQueryString(request.RequestUri.Query)) : Change(request.Method, parts, body);
    }

    private HttpResponseMessage Read(string[] parts, System.Collections.Specialized.NameValueCollection query)
    {
        if (parts.Length == 0)
        {
            return ReadingsBeforeTheRealmIsImported-- > 0 ? Answer(HttpStatusCode.NotFound) : Answer(HttpStatusCode.OK, new JsonObject { ["realm"] = "pricing" });
        }

        return parts switch
        {
            ["roles", var role] => Entry("roles", "name", role) is { } found ? Answer(HttpStatusCode.OK, found.DeepClone()) : Answer(HttpStatusCode.NotFound),
            ["client-scopes"] => Answer(HttpStatusCode.OK, Listed(In("client-scopes"))),
            ["clients"] => Answer(HttpStatusCode.OK, Listed(In("clients").Where(client => client["clientId"]!.GetValue<string>() == query["clientId"]))),
            ["users"] when query["exact"] == "true" => Answer(HttpStatusCode.OK, Listed(In("users").Where(user => user["username"]!.GetValue<string>() == query["username"]))),
            ["clients", var client, var assignment] => Answer(HttpStatusCode.OK, Listed(Set(ScopesOfClients, $"{NameOf("clients", client, "clientId")} {assignment}").Select(scope => Entry("client-scopes", "name", scope)!))),
            _ => Answer(HttpStatusCode.BadRequest),
        };
    }

    private HttpResponseMessage Change(HttpMethod method, string[] parts, JsonNode? body)
    {
        Changes.Add($"{method} {string.Join('/', parts)}");
        switch (parts)
        {
            case ["roles" or "client-scopes" or "clients" or "users"] when method == HttpMethod.Post:
                var created = Answer(HttpStatusCode.Created);
                created.Headers.Location = new Uri($"https://keycloak.test{RealmPath}/{parts[0]}/{Add(parts[0], body!.AsObject())}");
                return created;
            case ["clients", var client] when method == HttpMethod.Put:
                entries[$"clients/{client}"] = body!.AsObject();
                return Answer(HttpStatusCode.NoContent);
            case ["clients", var client, var assignment, var scope] when method == HttpMethod.Put:
                Assign(NameOf("clients", client, "clientId"), assignment, NameOf("client-scopes", scope, "name"));
                return Answer(HttpStatusCode.NoContent);
            case ["client-scopes", var scope, "scope-mappings", "realm"]:
                Set(RolesOf, NameOf("client-scopes", scope, "name")).UnionWith(NamesIn(body!));
                return Answer(HttpStatusCode.NoContent);
            case ["users", var user, "role-mappings", "realm"]:
                Set(RolesOf, NameOf("users", user, "username")).UnionWith(NamesIn(body!));
                return Answer(HttpStatusCode.NoContent);
            case ["partialImport"]:
                ImportedAccounts = body!.AsObject();
                return Answer(HttpStatusCode.OK);
            default:
                return Answer(HttpStatusCode.BadRequest, new JsonObject { ["error"] = "unknown request" });
        }
    }

    private IEnumerable<JsonObject> In(string collection) => entries.Where(entry => entry.Key.StartsWith($"{collection}/", StringComparison.Ordinal)).Select(entry => entry.Value);

    private string NameOf(string collection, string identifier, string naming) => entries[$"{collection}/{identifier}"][naming]!.GetValue<string>();

    private static IEnumerable<string> NamesIn(JsonNode roles) => roles.AsArray().Select(role => role!["name"]!.GetValue<string>());

    private static JsonArray Listed(IEnumerable<JsonObject> found) => new([.. found.Select(entry => entry.DeepClone())]);

    private static SortedSet<string> Set(Dictionary<string, SortedSet<string>> sets, string key) =>
        sets.TryGetValue(key, out var existing) ? existing : sets[key] = new SortedSet<string>(StringComparer.Ordinal);

    private static HttpResponseMessage Answer(HttpStatusCode status, JsonNode? body = null) => new(status) { Content = JsonContent.Create(body) };
}
