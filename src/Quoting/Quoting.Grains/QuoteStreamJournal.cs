using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Microsoft.Extensions.DependencyInjection;
using Orleans.Journaling;
using Orleans.Journaling.Json;
using Quoting.Entities;

namespace Quoting.Grains;

public static class QuoteStreamJournal
{
    public const string Request = "request";
    public const string Decisions = "decisions";
    public const string UnpublishedLegs = "unpublished-legs";
    public const string SettledAt = "settled-at";
    public const string HistoryArchived = "history-archived";
    public const string MarkOuts = "mark-outs";

    public static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
        TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
    };

    public static ISiloBuilder AddQuoteStreamJournal(this ISiloBuilder silo)
    {
        silo.Services.AddScoped<IRequestMemory, JournaledRequestMemory>();
        return silo.AddJournaling().UseJsonJournalFormat(journal => journal.SerializerOptions = Wire);
    }

    public static ISiloBuilder AddQuoteStreamSnapshots(this ISiloBuilder silo)
    {
        silo.Services.AddScoped<IRequestMemory, SnapshotRequestMemory>();
        return silo;
    }

    public static void AppendNewDecisions(IList<StreamDecision> journaled, IReadOnlyList<StreamDecision> current)
    {
        var lastJournaled = journaled.Count == 0 ? -1 : LastIndexOf(current, journaled[^1]);
        if (journaled.Count > 0 && lastJournaled < 0)
        {
            journaled.Clear();
        }

        for (var index = lastJournaled + 1; index < current.Count; index++)
        {
            if (journaled.Count == RequestDecisions.KeptDecisions)
            {
                journaled.RemoveAt(1);
            }

            journaled.Add(current[index]);
        }
    }

    private static int LastIndexOf(IReadOnlyList<StreamDecision> decisions, StreamDecision decision)
    {
        for (var index = decisions.Count - 1; index >= 0; index--)
        {
            if (decisions[index] == decision)
            {
                return index;
            }
        }

        return -1;
    }
}
