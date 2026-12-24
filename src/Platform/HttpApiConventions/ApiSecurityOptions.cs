namespace HttpApiConventions;

public sealed class ApiSecurityOptions
{
    public const string ConfigurationSectionName = "Authentication";

    public string Authority { get; set; } = string.Empty;

    public string? MetadataAddress { get; set; }

    public string Audience { get; set; } = string.Empty;

    public IReadOnlyList<string> ValidIssuers { get; set; } = [];

    public bool RequireHttpsMetadata { get; set; } = true;

    public ClientDirectoryOptions ClientDirectory { get; set; } = new();
}
