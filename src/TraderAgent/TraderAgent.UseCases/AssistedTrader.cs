namespace TraderAgent.UseCases;

public sealed record AssistedTrader(string Id, string Name)
{
    public string AsAuthor => $"{Name} (assistant)";
}
