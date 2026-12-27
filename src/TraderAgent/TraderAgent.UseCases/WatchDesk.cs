using System.Runtime.CompilerServices;
using System.Text;
using TraderAgent.Entities;

namespace TraderAgent.UseCases;

public interface IWatchedDesk
{
    Task<DeskSight?> LookAsync(TraderFocus focus, CancellationToken cancellationToken);
}

public interface IDeskSights
{
    Task<DeskSight?> ReadAsync(string trader);

    Task KeepAsync(string trader, DeskSight sight);
}

public interface IDeskEventsTold
{
    Task<IReadOnlyList<DeskEvent>> TakeAsync(string trader, IReadOnlyList<DeskEvent> events);

    Task GiveBackAsync(string trader, IReadOnlyList<DeskEvent> events);
}

public sealed record DeskEventsSeen(IReadOnlyList<DeskEvent> Events) : AnswerStep;

public sealed class WatchDesk(IWatchedDesk desk, IDeskSights sights, IDeskEventsTold told, AnswerTrader answering)
{
    public const int MostEventsDetailed = 10;

    public async IAsyncEnumerable<AnswerStep> LookAsync(AssistedTrader trader, TraderFocus focus, string language, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        if (await desk.LookAsync(focus, cancellationToken) is not { } now)
        {
            yield break;
        }

        var before = await sights.ReadAsync(trader.Id);
        await sights.KeepAsync(trader.Id, now);
        var happened = before is null ? [] : now.NewSince(before);
        var events = happened.Count == 0 ? [] : await told.TakeAsync(trader.Id, happened);
        if (before is null || events.Count == 0)
        {
            yield break;
        }

        var hasStarted = false;
        await foreach (var step in answering.AskAsync(trader, QuestionOn(events, language), cancellationToken))
        {
            if (step is AnswerEnded { Ending: AnswerEnding.AlreadyAnswering })
            {
                await told.GiveBackAsync(trader.Id, events);
                await sights.KeepAsync(trader.Id, before);
                yield break;
            }

            if (!hasStarted)
            {
                hasStarted = true;
                yield return new DeskEventsSeen(events);
            }

            yield return step;
        }
    }

    private static TraderQuestion QuestionOn(IReadOnlyList<DeskEvent> events, string language)
    {
        var question = new StringBuilder("The trader asked nothing: the desk tells you what just happened.\n");
        foreach (var happened in events.Take(MostEventsDetailed))
        {
            question.Append("- ").Append(happened.Told).Append('\n');
        }

        if (events.Count > MostEventsDetailed)
        {
            question.Append("- and ").Append(events.Count - MostEventsDetailed).Append(" more\n");
        }

        question.Append("Read what you need on the desk, then say in at most three sentences what deserves the attention of the trader and why. Propose an action only if the readings support it. If nothing deserves attention, say so in one sentence. Answer in ").Append(language).Append('.');
        return TraderQuestion.From(question.ToString()) ?? throw new InvalidOperationException("The events of one look are too long to be told.");
    }
}
