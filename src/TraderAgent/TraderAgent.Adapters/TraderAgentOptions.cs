using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.AI;
using TraderAgent.Entities;
using TraderAgent.UseCases;

namespace TraderAgent.Adapters;

public sealed class TraderAgentOptions
{
    public const string Section = "TraderAgent";

    public bool Enabled { get; set; }

    public bool SimulatesTheModel { get; set; }

    public string FoundryResource { get; set; } = "";

    public string? FoundryApiKey { get; set; }

    [Required]
    public string Model { get; set; } = "claude-opus-5-5";

    public string? RefusalFallbackModel { get; set; } = "claude-opus-4-8";

    [AllowedValues(ReasoningEffort.Low, ReasoningEffort.Medium, ReasoningEffort.High, ReasoningEffort.ExtraHigh)]
    public ReasoningEffort Effort { get; set; } = ReasoningEffort.Medium;

    [Range(1_024, 128_000)]
    public int MostOutputTokensPerModelCall { get; set; } = 32_000;

    [Range(1L, long.MaxValue)]
    public long DailyTokensPerTrader { get; set; } = 500_000;

    [Range(1, 40)]
    public int MostModelCallsPerQuestion { get; set; } = 12;

    [Range(typeof(TimeSpan), "00:00:10", "00:15:00")]
    public TimeSpan LongestAnswer { get; set; } = TimeSpan.FromMinutes(3);

    [Range(typeof(TimeSpan), "1.00:00:00", "30.00:00:00")]
    public TimeSpan ConversationRetention { get; set; } = TimeSpan.FromDays(30);

    public Dictionary<DeskAction, ActionSettingOptions> Actions { get; } = [];

    [Range(typeof(TimeSpan), "00:00:05", "00:05:00")]
    public TimeSpan ApprovalTimeout { get; set; } = TimeSpan.FromSeconds(30);

    [Range(1, 60)]
    public int MostActionsPerMinute { get; set; } = 10;

    [Range(typeof(TimeSpan), "00:00:00", "00:10:00")]
    public TimeSpan PauseBetweenActionsOnARequest { get; set; } = TimeSpan.FromSeconds(10);

    public AgentActionRules ToActionRules() =>
        new(Actions.ToDictionary(action => action.Key, action => new ActionSetting(action.Value.Autonomy, action.Value.Bound)), ApprovalTimeout, MostActionsPerMinute, PauseBetweenActionsOnARequest);

    public TraderAgentLimits ToLimits() => new(new DailyTokenCeiling(DailyTokensPerTrader), MostModelCallsPerQuestion, LongestAnswer);
}

public sealed class ActionSettingOptions
{
    public ActionAutonomy Autonomy { get; set; }

    public decimal Bound { get; set; }
}
