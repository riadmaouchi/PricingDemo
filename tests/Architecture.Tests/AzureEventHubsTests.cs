using System.Reflection;
using System.Text.RegularExpressions;
using Messaging;

namespace Architecture.Tests;

public sealed partial class AzureEventHubsTests
{
    private static readonly string[] FoundationsValuesPath = ["deploy", "helm", "azure-foundations", "values.yaml"];

    [Theory]
    [InlineData("latestValueOnly", DeliveryGuarantee.LatestValueOnly)]
    [InlineData("durable", DeliveryGuarantee.Durable)]
    public void Every_published_topic_is_an_event_hub_of_the_azure_foundations_with_its_delivery_guarantee(string retention, DeliveryGuarantee guarantee)
    {
        var published = PlatformArchitecture.PlatformAssemblies
            .SelectMany(assembly => assembly.GetTypes())
            .SelectMany(type => type.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.DeclaredOnly))
            .Where(field => field.FieldType == typeof(Topic))
            .Select(field => (Topic)field.GetValue(null)!)
            .Where(topic => topic.Guarantee == guarantee)
            .Select(topic => topic.Name);

        EventHubsKept(retention).ShouldBe(published, ignoreOrder: true);
    }

    private static string[] EventHubsKept(string retention)
    {
        var values = File.ReadAllText(Path.Combine([RepositoryRoot(), .. FoundationsValuesPath]));
        var hubs = Regex.Match(values, $@"^  {retention}:\r?\n(?<hubs>(?:    - \S+\r?\n)+)", RegexOptions.Multiline | RegexOptions.ExplicitCapture, TimeSpan.FromSeconds(1));
        return [.. HubName().Matches(hubs.Groups["hubs"].Value).Select(hub => hub.Groups["name"].Value)];
    }

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "PricingDemo.slnx")))
        {
            directory = directory.Parent;
        }

        return directory.ShouldNotBeNull().FullName;
    }

    [GeneratedRegex(@"- (?<name>\S+)", RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex HubName();
}
