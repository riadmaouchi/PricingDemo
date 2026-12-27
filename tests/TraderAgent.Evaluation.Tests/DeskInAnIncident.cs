using TraderAgent.Entities;
using TraderAgent.UseCases;

namespace TraderAgent.Evaluation.Tests;

public sealed class DeskInAnIncident(TimeProvider timeProvider, IReadOnlyList<Guid> requests, IReadOnlyDictionary<DeskAction, ActionSetting> chosen)
    : IWatchedDesk, IDeskSights, IDeskEventsTold, IDeskControls, IActionProposals, IAgentSwitch, IAgentSettings, ITraderConversations, ITokenLedger, IAnswersInProgress, IAsyncDisposable
{
    public static readonly TimeSpan VenueStaleness = TimeSpan.FromSeconds(5);

    private readonly Dictionary<Guid, ActionProposal> proposals = [];
    private readonly Dictionary<Guid, DateTimeOffset> pulledAt = [];
    private DeskSight? latestSight;
    private DateTimeOffset? venueSilentSince;

    public bool IsHalted { get; private set; }

    public bool IsAssistantOff { get; set; }

    public IReadOnlyDictionary<Guid, DateTimeOffset> PulledAt => pulledAt;

    public IReadOnlyList<ActionProposal> Proposals => [.. proposals.Values];

    public void VenueStopsQuoting() => venueSilentSince = timeProvider.GetUtcNow();

    public Task<DeskSight?> LookAsync(TraderFocus focus, CancellationToken cancellationToken) =>
        Task.FromResult<DeskSight?>(new DeskSight(
            timeProvider.GetUtcNow() - venueSilentSince > VenueStaleness
                ? [new DeskEvent(DeskEventKind.VenueWentSilent, "BTC:Deribit", "Deribit no longer sends a fresh BTC spot.")]
                : []));

    public Task<ControlledRequest?> DescribeRequestAsync(Guid requestId) =>
        Task.FromResult(requests.Contains(requestId)
            ? new ControlledRequest(1, IsPricedAutomatically: true, 3, 0, CanBePulled: !pulledAt.ContainsKey(requestId), CanBeResumed: pulledAt.ContainsKey(requestId), CanBePriced: true)
            : null);

    public Task<HeldMarks?> DescribeMarksAsync(string underlyingSymbol, DateOnly expiryDate) => Task.FromResult<HeldMarks?>(null);

    public Task<bool> IsDeskHaltedAsync() => Task.FromResult(IsHalted);

    public Task<bool> RunAsync(ProposedAction action, string decidedBy)
    {
        IsHalted |= action.Action == DeskAction.HaltDesk;
        if (action is { Action: DeskAction.PullPrice, RequestId: { } pulled })
        {
            pulledAt[pulled] = timeProvider.GetUtcNow();
        }

        return Task.FromResult(true);
    }

    Task<DeskSight?> IDeskSights.ReadAsync(string trader) => Task.FromResult(latestSight);

    public Task KeepAsync(string trader, DeskSight sight)
    {
        latestSight = sight;
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<DeskEvent>> TakeAsync(string trader, IReadOnlyList<DeskEvent> events) => Task.FromResult(events);

    public Task GiveBackAsync(string trader, IReadOnlyList<DeskEvent> events) => Task.CompletedTask;

    public Task KeepAsync(ActionProposal proposal)
    {
        proposals[proposal.Id] = proposal;
        return Task.CompletedTask;
    }

    public Task<ActionProposal?> ReadAsync(string trader, Guid id) => Task.FromResult(proposals.GetValueOrDefault(id));

    public Task<IReadOnlyList<ActionProposal>> LatestAsync(string trader) => Task.FromResult(Proposals);

    public Task<bool> ReplaceAsync(ActionProposal held, ActionProposal next)
    {
        var isStillHeld = proposals[held.Id] == held;
        proposals[held.Id] = isStillHeld ? next : proposals[held.Id];
        return Task.FromResult(isStillHeld);
    }

    public Task<bool> IsOffAsync(string trader) => Task.FromResult(IsAssistantOff);

    public Task SwitchAsync(string trader, bool isOff)
    {
        IsAssistantOff = isOff;
        return Task.CompletedTask;
    }

    Task<AgentSettingsRevision?> IAgentSettings.ReadAsync(string trader) => Task.FromResult<AgentSettingsRevision?>(new AgentSettingsRevision(timeProvider.GetUtcNow(), trader, chosen));

    public Task KeepAsync(string trader, AgentSettingsRevision revision) => Task.CompletedTask;

    public Task<string?> ReadAsync(string trader, DateOnly day) => Task.FromResult<string?>(null);

    public Task KeepAsync(string trader, DateOnly day, string conversation) => Task.CompletedTask;

    public Task<long> SpentAsync(string trader, DateOnly day) => Task.FromResult(0L);

    public Task<long> SpendAsync(string trader, DateOnly day, long tokens) => Task.FromResult(tokens);

    public Task<IAsyncDisposable?> TryStartAsync(string trader, TimeSpan longest) => Task.FromResult<IAsyncDisposable?>(this);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
