using Quoting.Contracts;
using Quoting.Entities;

namespace Quoting.Grains;

internal static class LimitRaiseMapping
{
    public static DeskLimitRaise ToContract(LimitRaise raise) =>
        new(
            raise.Id,
            raise.Limit.ToString(),
            raise.UsualLimit,
            raise.RaisedTo,
            raise.Reason,
            raise.AskedBy.Id,
            raise.AskedBy.Name,
            raise.AskedAt,
            raise.EndsAt,
            raise.ApprovedBy?.Id,
            raise.ApprovedBy?.Name,
            raise.ApprovedAt);

    public static LimitRaise ToEntity(DeskLimitRaise raise) =>
        new(
            raise.RaiseId,
            Enum.Parse<DeskLimit>(raise.Limit),
            raise.UsualLimit,
            raise.RaisedTo,
            raise.Reason,
            new DeskTrader(raise.AskedById, raise.AskedBy),
            raise.AskedAt,
            raise.EndsAt,
            raise is { ApprovedById: { } approverId, ApprovedBy: { } approver } ? new DeskTrader(approverId, approver) : null,
            raise.ApprovedAt);
}
