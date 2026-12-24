using HttpApiConventions;

namespace TraderAgent.Api;

public static class TraderAgentApiScopes
{
    public static readonly ApiScope Ask = new("trader-agent.ask", "Ask the desk assistant a question as the signed-in trader; it reads the desk and changes nothing.");

    public static readonly IReadOnlyList<ApiScope> All = [Ask];
}
