using HttpApiConventions;

namespace Positions.Api;

public static class PositionsApiScopes
{
    public static readonly ApiScope Read = new("positions.read", "Read the positions the desk holds from its executed trades.");

    public static readonly IReadOnlyList<ApiScope> All = [Read];
}
