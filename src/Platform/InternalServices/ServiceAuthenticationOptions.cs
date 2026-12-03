namespace InternalServices;

public sealed class ServiceAuthenticationOptions
{
    public const string ConfigurationSectionName = "ServiceAuthentication";

    public Uri TokenEndpoint { get; set; } = new("http://localhost:8080/realms/pricing/protocol/openid-connect/token");

    public string ClientId { get; set; } = string.Empty;

    public string ClientSecret { get; set; } = string.Empty;

    public string Scope { get; set; } = string.Empty;
}
