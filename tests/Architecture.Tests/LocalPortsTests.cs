using System.Text.Json;

namespace Architecture.Tests;

public sealed class LocalPortsTests
{
    [Fact]
    public void Every_service_listens_on_its_own_ports_on_a_workstation()
    {
        var addresses = LaunchSettings.SelectMany(AddressesOf).ToList();

        addresses.Count.ShouldBeGreaterThan(10);
        addresses.GroupBy(address => address.Port).Where(shared => shared.Count() > 1).SelectMany(shared => shared).ShouldBeEmpty();
    }

    private static IEnumerable<FileInfo> LaunchSettings
    {
        get
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory.GetFiles("PricingDemo.slnx").Length == 0)
            {
                directory = directory.Parent.ShouldNotBeNull();
            }

            return directory.GetDirectories("src").Single().EnumerateDirectories("Properties", SearchOption.AllDirectories).SelectMany(properties => properties.GetFiles("launchSettings.json"));
        }
    }

    private static IEnumerable<(string Service, int Port)> AddressesOf(FileInfo launchSettings)
    {
        using var content = launchSettings.OpenRead();
        using var settings = JsonDocument.Parse(content);
        return
        [
            .. settings.RootElement.GetProperty("profiles").EnumerateObject()
                .Where(profile => profile.Value.TryGetProperty("applicationUrl", out _))
                .SelectMany(profile => profile.Value.GetProperty("applicationUrl").GetString().ShouldNotBeNull().Split(';'))
                .Select(address => (launchSettings.Directory.ShouldNotBeNull().Parent.ShouldNotBeNull().Name, new Uri(address).Port)),
        ];
    }
}
