namespace Architecture.Tests;

public sealed class ContextsUnderTheRulesTests
{
    private static readonly string[] ProjectsOfAContext = ["Entities", "UseCases", "Contracts", "Adapters", "Grains", "Api", "Silo", "Feeder", "Recorder", "Backtester"];

    private static DirectoryInfo Sources()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory.GetFiles("PricingDemo.slnx").Length == 0)
        {
            directory = directory.Parent ?? throw new InvalidOperationException("The solution is above the test output.");
        }

        return new DirectoryInfo(Path.Combine(directory.FullName, "src"));
    }

    [Fact]
    public void Every_context_of_the_sources_is_held_to_the_rules()
    {
        var contexts = Sources().GetDirectories().Where(context => context.GetDirectories($"{context.Name}.Entities").Length > 0).Select(context => context.Name);

        PlatformArchitecture.BoundedContexts.ShouldBe(contexts, ignoreOrder: true);
        PlatformArchitecture.BoundedContextsWithUseCases.ShouldBe(PlatformArchitecture.BoundedContexts);
    }

    [Fact]
    public void Every_project_of_a_context_is_loaded_by_the_rules()
    {
        var projects = Sources().GetFiles("*.csproj", SearchOption.AllDirectories)
            .Select(project => Path.GetFileNameWithoutExtension(project.Name))
            .Where(project => ProjectsOfAContext.Any(layer => PlatformArchitecture.BoundedContexts.Contains(project.Split('.')[0]) && project.EndsWith($".{layer}", StringComparison.Ordinal)));

        projects.Except(PlatformArchitecture.PlatformAssemblies.Select(assembly => assembly.GetName().Name)).ShouldBeEmpty();
    }
}
