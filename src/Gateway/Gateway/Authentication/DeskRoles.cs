using Microsoft.AspNetCore.Authorization;

namespace Gateway.Authentication;

public static class DeskRoles
{
    public const string ClaimType = "desk_roles";
    public const string ClientPolicy = "desk-client";
    public const string TraderPolicy = "desk-trader";
    private const string Client = "client";
    public const string Trader = "trader";

    public static void AddDeskRolePolicies(this AuthorizationBuilder authorization)
    {
        authorization
            .AddPolicy(ClientPolicy, policy => policy.RequireAuthenticatedUser().RequireClaim(ClaimType, Client))
            .AddPolicy(TraderPolicy, policy => policy.RequireAuthenticatedUser().RequireClaim(ClaimType, Trader));
    }
}
