using Microsoft.Extensions.DependencyInjection;
using Orleans.Journaling;
using Quoting.Entities;

namespace Quoting.Grains;

public sealed class JournaledRequestMemory(
    IDurableStateManager journal,
    [FromKeyedServices(QuoteStreamJournal.Request)] IDurableValue<QuoteStreamSnapshot?> journaledRequest,
    [FromKeyedServices(QuoteStreamJournal.Decisions)] IDurableList<StreamDecision> journaledDecisions,
    [FromKeyedServices(QuoteStreamJournal.UnpublishedLegs)] IDurableValue<Guid[]?> journaledUnpublishedLegs,
    [FromKeyedServices(QuoteStreamJournal.SettledAt)] IDurableValue<DateTimeOffset?> journaledSettledAt,
    [FromKeyedServices(QuoteStreamJournal.HistoryArchived)] IDurableValue<bool> journaledHistoryArchived,
    [FromKeyedServices(QuoteStreamJournal.MarkOuts)] IDurableList<MarkOutPoint> journaledMarkOuts) : IRequestMemory
{
    public KeptRequest? Recall() =>
        journaledRequest.Value is { } request
            ? new KeptRequest(request with { Decisions = [.. journaledDecisions] }, journaledUnpublishedLegs.Value ?? [], journaledSettledAt.Value, journaledHistoryArchived.Value, [.. journaledMarkOuts])
            : null;

    public async Task KeepAsync(KeptRequest request)
    {
        journaledRequest.Value = request.Request with { Decisions = [] };
        QuoteStreamJournal.AppendNewDecisions(journaledDecisions, request.Request.Decisions);
        journaledUnpublishedLegs.Value = [.. request.UnpublishedLegs];
        journaledSettledAt.Value = request.SettledAt;
        journaledHistoryArchived.Value = request.HistoryArchived;
        for (var index = journaledMarkOuts.Count; index < request.MarkOuts.Count; index++)
        {
            journaledMarkOuts.Add(request.MarkOuts[index]);
        }

        await journal.WriteStateAsync(CancellationToken.None);
    }
}
