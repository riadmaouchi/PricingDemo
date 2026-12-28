using Microsoft.EntityFrameworkCore;
using Npgsql;
using RequestHistory.Entities;
using RequestHistory.UseCases;

namespace RequestHistory.Adapters.Persistence;

public sealed class EntityFrameworkDeskDecisionArchive(RequestHistoryDbContext context) : IDeskDecisionArchive
{
    public async Task<bool> KeepAsync(DeskDecision decision, CancellationToken cancellationToken)
    {
        context.DeskDecisions.Add(new DeskDecisionRecord
        {
            DecisionId = decision.DecisionId,
            DecidedAt = decision.DecidedAt.ToUniversalTime(),
            DecidedBy = decision.DecidedBy,
            Kind = decision.Kind,
            UnderlyingSymbol = decision.UnderlyingSymbol,
            ExpiryDate = decision.ExpiryDate,
            Before = decision.Before,
            After = decision.After,
            Reason = decision.Reason,
        });
        try
        {
            await context.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return false;
        }
    }

    public IAsyncEnumerable<DeskDecision> DecidedBetweenAsync(DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken) =>
        context.DeskDecisions.AsNoTracking()
            .Where(decision => decision.DecidedAt >= from && decision.DecidedAt < before)
            .OrderBy(decision => decision.DecidedAt)
            .ThenBy(decision => decision.DecisionId)
            .Select(decision => new DeskDecision(
                decision.DecisionId,
                decision.DecidedAt,
                decision.DecidedBy,
                decision.Kind,
                decision.UnderlyingSymbol,
                decision.ExpiryDate,
                decision.Before,
                decision.After,
                decision.Reason))
            .AsAsyncEnumerable();
}
