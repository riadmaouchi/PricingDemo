namespace Architecture.Tests;

public sealed class NamingConventionsTests
{
    private const string NamespaceOfTheMessagePackSourceGenerator = "MessagePack";

    private static readonly string[] ForbiddenGenericNames = ["Core", "Domain", "Common", "Shared", "Helpers", "Helper", "Utils", "Utilities", "Misc", "Manager"];

    [Fact]
    public void No_assembly_namespace_or_type_uses_a_generic_catch_all_name()
    {
        var offenders = PlatformArchitecture.PlatformAssemblies
            .SelectMany(assembly => assembly.GetTypes())
            .Where(type => type.Namespace is not null && !type.IsDefined(typeof(System.Runtime.CompilerServices.CompilerGeneratedAttribute), false))
            .Where(type => type.Namespace != NamespaceOfTheMessagePackSourceGenerator)
            .Where(type => !type.Namespace!.StartsWith("Microsoft", StringComparison.Ordinal) && !type.Namespace.StartsWith("Orleans", StringComparison.Ordinal))
            .Where(type => type.Namespace!.Split('.').Concat([type.Name]).Any(IsGenericCatchAllName))
            .Select(type => type.FullName)
            .ToList();

        offenders.ShouldBeEmpty();
    }

    private static bool IsGenericCatchAllName(string segment) =>
        ForbiddenGenericNames.Any(forbidden => segment.Equals(forbidden, StringComparison.Ordinal)
            || segment.EndsWith(forbidden, StringComparison.Ordinal) && forbidden is "Helper" or "Helpers" or "Utils" or "Manager");
}
