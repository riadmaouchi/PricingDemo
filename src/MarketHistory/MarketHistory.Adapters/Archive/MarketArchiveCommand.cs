using MarketHistory.UseCases;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MarketHistory.Adapters.Archive;

public static partial class MarketArchiveCommand
{
    public const string CommandLineSwitch = "--archive-market-days";

    public static bool IsRequested(IReadOnlyCollection<string> commandLineArguments) => commandLineArguments.Contains(CommandLineSwitch);

    public static IHostApplicationBuilder AddMarketArchive(this IHostApplicationBuilder builder)
    {
        builder.Services.AddOptions<MarketArchiveOptions>()
            .BindConfiguration(MarketArchiveOptions.SectionName)
            .Validate(options => options.DaysToCatchUp >= 1, "MarketHistory:Archive:DaysToCatchUp catches up at least one day.");
        builder.Services.AddSingleton<IMarketArchive>(services => new FileSystemMarketArchive(services.GetRequiredService<IOptions<MarketArchiveOptions>>().Value.Directory));
        builder.Services.AddScoped<ExportMarketDay>();
        builder.Services.AddScoped<ArchiveFinishedMarketDays>();
        return builder;
    }

    public static async Task<IReadOnlyList<DayExportOutcome>> ArchiveFinishedMarketDaysAsync(this IServiceProvider services, CancellationToken cancellationToken = default)
    {
        var options = services.GetRequiredService<IOptions<MarketArchiveOptions>>().Value;
        if (string.IsNullOrWhiteSpace(options.Directory))
        {
            throw new InvalidOperationException("MarketHistory:Archive:Directory names no directory to archive into.");
        }

        await using var scope = services.CreateAsyncScope();
        var outcomes = await scope.ServiceProvider.GetRequiredService<ArchiveFinishedMarketDays>().ArchiveAsync(options.DaysToCatchUp, cancellationToken);
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(MarketArchiveCommand));
        foreach (var outcome in outcomes)
        {
            LogOutcome(logger, outcome.Path.RelativePath, outcome.Outcome, outcome.Rows);
        }

        return outcomes;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Market archive {Path}: {Outcome} ({Rows} rows)")]
    private static partial void LogOutcome(ILogger logger, string path, DayExport outcome, int rows);
}
