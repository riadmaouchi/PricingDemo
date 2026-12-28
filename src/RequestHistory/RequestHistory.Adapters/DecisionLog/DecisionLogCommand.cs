using Azure.Identity;
using Azure.Storage.Blobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RequestHistory.UseCases;

namespace RequestHistory.Adapters.DecisionLog;

public sealed class DecisionLogOptions
{
    public const string SectionName = "RequestHistory:DecisionLog";

    public Uri? BlobContainer { get; set; }

    public int DaysToCatchUp { get; set; } = 7;
}

public static partial class DecisionLogCommand
{
    public const string CommandLineSwitch = "--archive-decision-log";

    public static bool IsRequested(IReadOnlyCollection<string> commandLineArguments) => commandLineArguments.Contains(CommandLineSwitch);

    public static IHostApplicationBuilder AddDecisionLogArchive(this IHostApplicationBuilder builder)
    {
        builder.Services.AddOptions<DecisionLogOptions>()
            .BindConfiguration(DecisionLogOptions.SectionName)
            .Validate(options => options.DaysToCatchUp >= 1, "RequestHistory:DecisionLog:DaysToCatchUp catches up at least one day.")
            .Validate(options => options.BlobContainer is not null, "RequestHistory:DecisionLog:BlobContainer names the blob container that keeps the decision log.");
        builder.Services.AddSingleton<IDecisionLogArchive>(services =>
            new BlobDecisionLogArchive(new BlobContainerClient(services.GetRequiredService<IOptions<DecisionLogOptions>>().Value.BlobContainer, new DefaultAzureCredential())));
        builder.Services.AddScoped<ArchiveDecisionLog>();
        return builder;
    }

    public static async Task ArchiveDecisionLogAsync(this IServiceProvider services, CancellationToken cancellationToken = default)
    {
        var options = services.GetRequiredService<IOptions<DecisionLogOptions>>().Value;
        await using var scope = services.CreateAsyncScope();
        var archived = await scope.ServiceProvider.GetRequiredService<ArchiveDecisionLog>().ArchiveFinishedDaysAsync(options.DaysToCatchUp, cancellationToken);
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(DecisionLogCommand));
        foreach (var log in archived)
        {
            LogOutcome(logger, log.Outcome == DecisionLogOutcome.Completed ? LogLevel.Warning : LogLevel.Information, log.File.RelativePath, log.Outcome);
        }
    }

    [LoggerMessage(Message = "Decision log {Path}: {Outcome}")]
    private static partial void LogOutcome(ILogger logger, LogLevel level, string path, DecisionLogOutcome outcome);
}
