using TraderAgent.Entities;

namespace TraderAgent.UseCases;

public sealed class TraderPolicies(IAgentSettings settings, AgentActionRules rules, TimeProvider timeProvider)
{
    private static readonly IReadOnlyDictionary<DeskAction, ActionSetting> NothingChosen = new Dictionary<DeskAction, ActionSetting>();

    public async Task<AgentPolicy> OfAsync(string trader) => new(rules.DeskCeiling, (await settings.ReadAsync(trader))?.Settings ?? NothingChosen);

    public async Task<IReadOnlyList<DeskAction>> ChooseAsync(AssistedTrader trader, IReadOnlyDictionary<DeskAction, ActionSetting> chosen)
    {
        var desk = new AgentPolicy(rules.DeskCeiling, NothingChosen);
        DeskAction[] beyondTheDesk = [.. chosen.Where(choice => !desk.Allows(choice.Key, choice.Value)).Select(choice => choice.Key)];
        if (beyondTheDesk.Length == 0)
        {
            await settings.KeepAsync(trader.Id, new AgentSettingsRevision(timeProvider.GetUtcNow(), trader.Name, chosen));
        }

        return beyondTheDesk;
    }
}
