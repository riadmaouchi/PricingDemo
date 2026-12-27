namespace TraderAgent.Entities;

public enum DeskAction
{
    PullPrice,
    HaltDesk,
    WidenSpread,
    NarrowSpread,
    ResumePrice,
    ShiftVolatility,
    ChangeDeskMarks,
}

public enum ActionAutonomy
{
    Off,
    Propose,
    Bounded,
    Auto,
}

public static class DeskActionLimits
{
    public static bool CanWait(this DeskAction action) => action is not (DeskAction.PullPrice or DeskAction.HaltDesk);

    public static ActionAutonomy MostAutonomy(this DeskAction action) => action switch
    {
        DeskAction.PullPrice or DeskAction.HaltDesk => ActionAutonomy.Auto,
        DeskAction.WidenSpread => ActionAutonomy.Bounded,
        _ => ActionAutonomy.Propose,
    };
}
