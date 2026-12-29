using System.Runtime.CompilerServices;

namespace Architecture.Tests;

public sealed class BoundSettingsTests
{
    private const string SettingsSuffix = "Options";

    [Fact]
    public void Settings_can_be_written_by_the_generated_configuration_binding_which_skips_init_only_properties()
    {
        var settings = PlatformArchitecture.PlatformAssemblies
            .SelectMany(assembly => assembly.GetTypes())
            .Where(type => type is { IsClass: true, IsAbstract: false } && type.Name.EndsWith(SettingsSuffix, StringComparison.Ordinal))
            .ToList();

        var neverBound = settings
            .SelectMany(type => type.GetProperties().Where(property =>
                property.SetMethod?.ReturnParameter.GetRequiredCustomModifiers().Contains(typeof(IsExternalInit)) == true).Select(property => $"{type.FullName}.{property.Name}"));

        settings.ShouldNotBeEmpty();
        neverBound.ShouldBeEmpty();
    }
}
