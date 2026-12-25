namespace TraderAgent.Entities;

public readonly record struct ActionSetting(ActionAutonomy Autonomy, decimal Bound = 0)
{
    public ActionSetting Within(ActionSetting ceiling) =>
        new(Autonomy < ceiling.Autonomy ? Autonomy : ceiling.Autonomy, decimal.Min(Bound, ceiling.Bound));
}

public enum ActionRuling
{
    RunsAtOnce,
    WaitsForTheTrader,
    AgentSwitchedOff,
    ActionTurnedOff,
    DeskHalted,
}

public readonly record struct DeskCondition(bool IsAgentSwitchedOff, bool IsDeskHalted);

public sealed class AgentPolicy(IReadOnlyDictionary<DeskAction, ActionSetting> deskCeiling, IReadOnlyDictionary<DeskAction, ActionSetting> traderSettings)
{
    public IReadOnlyList<DeskAction> OfferedActions => [.. Enum.GetValues<DeskAction>().Where(action => SettingOf(action).Autonomy != ActionAutonomy.Off)];

    public ActionSetting SettingOf(DeskAction action)
    {
        var ceiling = deskCeiling.GetValueOrDefault(action);
        return traderSettings.GetValueOrDefault(action, ceiling)
            .Within(ceiling)
            .Within(ceiling with { Autonomy = action.MostAutonomy() });
    }

    public ActionRuling RulingOn(DeskAction action, decimal size, DeskCondition desk)
    {
        if (desk.IsAgentSwitchedOff)
        {
            return ActionRuling.AgentSwitchedOff;
        }

        if (desk.IsDeskHalted && action != DeskAction.HaltDesk)
        {
            return ActionRuling.DeskHalted;
        }

        var setting = SettingOf(action);
        return setting.Autonomy switch
        {
            ActionAutonomy.Off => ActionRuling.ActionTurnedOff,
            ActionAutonomy.Auto => ActionRuling.RunsAtOnce,
            ActionAutonomy.Bounded when size > 0 && size <= setting.Bound => ActionRuling.RunsAtOnce,
            _ => ActionRuling.WaitsForTheTrader,
        };
    }
}
