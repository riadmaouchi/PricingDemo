using HttpApiConventions;

namespace TraderAgent.Api;

public static class TraderAgentApiScopes
{
    public static readonly ApiScope Ask = new("trader-agent.ask", "Ask the desk assistant a question as the signed-in trader; and decide on the actions it proposes.");

    public static readonly IReadOnlyList<ApiScope> All = [Ask];
}
