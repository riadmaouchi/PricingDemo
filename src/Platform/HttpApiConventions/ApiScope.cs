namespace HttpApiConventions;

public sealed record ApiScope(string Name, string Description)
{
    public bool IsOpenToClients { get; init; }
}
