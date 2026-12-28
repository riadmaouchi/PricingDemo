using System.Runtime.InteropServices;

namespace Architecture.Tests;

public sealed class CompiledOutputTests
{
    [Fact]
    public void The_compiled_solution_holds_the_native_libraries_of_this_machine_only()
    {
        var thisMachine = RuntimeInformation.RuntimeIdentifier;
        string[] usable = [thisMachine, thisMachine.Split('-')[0], "unix"];

        var kept = Directory.GetDirectories(Path.Combine(AppContext.BaseDirectory, "runtimes")).Select(directory => Path.GetFileName(directory)).ToArray();

        kept.ShouldContain(thisMachine);
        kept.ShouldBeSubsetOf(usable);
    }
}
