namespace HttpApiConventions;

public sealed class ClientDirectoryOptions
{
    public string Issuer { get; set; } = string.Empty;

    public string Authority { get; set; } = string.Empty;

    public string Audience { get; set; } = string.Empty;

    public bool IsDeclared => Settings.Any(setting => !string.IsNullOrWhiteSpace(setting));

    private string[] Settings => [Issuer, Authority, Audience];

    public void RefuseAnIncompleteDeclaration()
    {
        if (Settings.Any(string.IsNullOrWhiteSpace))
        {
            throw new InvalidOperationException("The client directory needs its issuer, its authority and its audience.");
        }
    }
}
