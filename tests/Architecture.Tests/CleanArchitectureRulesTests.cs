using ArchUnitNET.xUnitV3;
using static ArchUnitNET.Fluent.ArchRuleDefinition;

namespace Architecture.Tests;

public sealed class CleanArchitectureRulesTests
{
    private const string OuterLayers = @"\.(UseCases|Adapters|Api|Grains|Silo|Feeder|Recorder|Backtester|Contracts)(\.|$)";
    private const string InfrastructureNamespaces = @"^(Microsoft\.EntityFrameworkCore|Orleans|NATS|Confluent|RabbitMQ|Grpc|Google\.Protobuf|Microsoft\.AspNetCore|OpenFeature|Messaging|Duende|Yarp)(\.|$)";

    public static TheoryData<string> BoundedContexts => [.. PlatformArchitecture.BoundedContexts];

    public static TheoryData<string> BoundedContextsWithUseCases => [.. PlatformArchitecture.BoundedContextsWithUseCases];

    [Theory]
    [MemberData(nameof(BoundedContexts))]
    public void Entities_depend_on_no_outer_layer(string boundedContext) =>
        Types().That().ResideInNamespaceMatching($@"^{boundedContext}\.Entities(\.|$)")
            .Should().NotDependOnAny(Types().That().ResideInNamespaceMatching($"^{boundedContext}{OuterLayers}"))
            .Check(PlatformArchitecture.Loaded);

    [Theory]
    [MemberData(nameof(BoundedContexts))]
    public void Entities_depend_on_no_infrastructure(string boundedContext) =>
        Types().That().ResideInNamespaceMatching($@"^{boundedContext}\.Entities(\.|$)")
            .Should().NotDependOnAny(Types().That().ResideInNamespaceMatching(InfrastructureNamespaces))
            .Check(PlatformArchitecture.Loaded);

    [Theory]
    [MemberData(nameof(BoundedContextsWithUseCases))]
    public void Use_cases_depend_only_on_entities_and_never_on_adapters_or_hosts(string boundedContext) =>
        Types().That().ResideInNamespaceMatching($@"^{boundedContext}\.UseCases(\.|$)")
            .Should().NotDependOnAny(Types().That().ResideInNamespaceMatching($@"^{boundedContext}\.(Adapters|Api|Grains|Silo|Feeder|Recorder|Backtester)(\.|$)"))
            .Check(PlatformArchitecture.Loaded);

    [Theory]
    [MemberData(nameof(BoundedContextsWithUseCases))]
    public void Use_cases_depend_on_no_infrastructure(string boundedContext) =>
        Types().That().ResideInNamespaceMatching($@"^{boundedContext}\.UseCases(\.|$)")
            .Should().NotDependOnAny(Types().That().ResideInNamespaceMatching(InfrastructureNamespaces))
            .Check(PlatformArchitecture.Loaded);

    [Theory]
    [MemberData(nameof(BoundedContexts))]
    public void Bounded_context_reaches_other_contexts_only_through_their_published_contracts(string boundedContext)
    {
        var otherContextInternals = string.Join('|', PlatformArchitecture.BoundedContexts.Where(other => other != boundedContext));
        Types().That().ResideInNamespaceMatching($@"^{boundedContext}\.")
            .Should().NotDependOnAny(Types().That().ResideInNamespaceMatching($@"^({otherContextInternals})\.(Entities|UseCases|Adapters|Api|Grains|Silo|Feeder|Recorder|Backtester)(\.|$)"))
            .Check(PlatformArchitecture.Loaded);
    }

    [Fact]
    public void The_pricing_oracle_of_the_tests_never_reaches_the_platform() =>
        Types().That().ResideInNamespaceMatching(@"^(Pricing|Quoting|Positions|Gateway)(\.|$)")
            .Should().NotDependOnAny(Types().That().ResideInNamespaceMatching(@"^QLNet(\.|$)"))
            .WithoutRequiringPositiveResults()
            .Check(PlatformArchitecture.Loaded);

    [Fact]
    public void Messaging_abstraction_knows_no_concrete_middleware() =>
        Types().That().ResideInNamespaceMatching(@"^Messaging$")
            .Should().NotDependOnAny(Types().That().ResideInNamespaceMatching(@"^(NATS|Confluent|RabbitMQ|Messaging\.Nats|Messaging\.RabbitMq|Messaging\.Redpanda)(\.|$)"))
            .Check(PlatformArchitecture.Loaded);

    [Fact]
    public void Only_transport_adapters_know_a_concrete_middleware() =>
        Types().That().ResideInNamespaceMatching(@"^(Instruments|PricingParameters|MarketData|Pricing|Quoting|Positions|Gateway)(\.|$)")
            .Should().NotDependOnAny(Types().That().ResideInNamespaceMatching(@"^(NATS|Confluent|RabbitMQ)(\.|$)"))
            .Check(PlatformArchitecture.Loaded);
}
