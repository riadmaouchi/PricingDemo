namespace TraderAgent.Entities;

public sealed record ProposedAction(DeskAction Action, Guid? RequestId, decimal? Value, decimal Size, long BasedOnVersion, string Why);

public enum ProposalStatus
{
    Waiting,
    Approved,
    Rejected,
    Expired,
    OutOfDate,
    Done,
    RefusedByTheDesk,
}

public sealed record ActionProposal(
    Guid Id,
    string Trader,
    ProposedAction Proposed,
    DateTimeOffset ProposedAt,
    DateTimeOffset ExpiresAt,
    bool RanAlone = false,
    ProposalStatus Status = ProposalStatus.Waiting,
    DateTimeOffset? SettledAt = null)
{
    public static ActionProposal Of(Guid id, string trader, ProposedAction proposed, DateTimeOffset now, TimeSpan approvalTimeout)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(approvalTimeout, TimeSpan.Zero);
        return new ActionProposal(id, trader, proposed, now, now + approvalTimeout);
    }

    public ActionProposal RunningAlone() => this with { RanAlone = true, Status = ProposalStatus.Approved, SettledAt = ProposedAt };

    public ActionProposal ApprovedBy(string trader, long currentVersion, DateTimeOffset now) =>
        DecidedBy(trader, currentVersion == Proposed.BasedOnVersion ? ProposalStatus.Approved : ProposalStatus.OutOfDate, now);

    public ActionProposal RejectedBy(string trader, DateTimeOffset now) => DecidedBy(trader, ProposalStatus.Rejected, now);

    public ActionProposal RefusedByTheDesk() => this with { Status = ProposalStatus.RefusedByTheDesk };

    public ActionProposal Done() => this with { Status = ProposalStatus.Done };

    public ActionProposal At(DateTimeOffset now) =>
        Status == ProposalStatus.Waiting && now >= ExpiresAt ? this with { Status = ProposalStatus.Expired, SettledAt = ExpiresAt } : this;

    private ActionProposal DecidedBy(string trader, ProposalStatus decision, DateTimeOffset now)
    {
        var current = At(now);
        return current.Status == ProposalStatus.Waiting && trader == Trader
            ? current with { Status = decision, SettledAt = now }
            : current;
    }
}
