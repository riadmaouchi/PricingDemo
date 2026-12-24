using HttpApiConventions;

namespace Instruments.Api;

public static class InstrumentsApiScopes
{
    public static readonly ApiScope Read = new("instruments.read", "Browse option contracts and chains.") { IsOpenToClients = true };
    public static readonly ApiScope Write = new("instruments.write", "List new option chains.");
    public static readonly ApiScope Import = new("instruments.import", "Import option chains from external catalogs.");

    public static readonly IReadOnlyList<ApiScope> All = [Read, Write, Import];
}
