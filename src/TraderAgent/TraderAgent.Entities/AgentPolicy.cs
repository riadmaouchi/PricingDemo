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

    public IReadOnlyList<DeskAction> OpenedByTheDesk => [.. Enum.GetValues<DeskAction>().Where(action => CeilingOf(action).Autonomy != ActionAutonomy.Off)];

    public ActionSetting CeilingOf(DeskAction action)
    {
        var ceiling = deskCeiling.GetValueOrDefault(action);
        return ceiling.Within(ceiling with { Autonomy = action.MostAutonomy() });
    }

    public ActionSetting SettingOf(DeskAction action)
    {
        var ceiling = CeilingOf(action);
        return traderSettings.GetValueOrDefault(action, ceiling with { Autonomy = ActionAutonomy.Propose }).Within(ceiling);
    }

    public bool Allows(DeskAction action, ActionSetting chosen) => chosen.Bound >= 0 && chosen == chosen.Within(CeilingOf(action));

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
