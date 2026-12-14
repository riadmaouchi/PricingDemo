using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.CompilerServices;
using Concurrency.Scenarios;

namespace Architecture.Tests;

public sealed class ConcurrencyRulesTests
{
    private const BindingFlags DeclaredFields =
        BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    private static readonly Type[] Guards = [typeof(object), typeof(Lock), typeof(SemaphoreSlim), typeof(ReaderWriterLockSlim), typeof(Mutex)];

    private static readonly Type[] ConcurrentCollections =
        [typeof(ConcurrentDictionary<,>), typeof(ConcurrentQueue<>), typeof(ConcurrentBag<>), typeof(ConcurrentStack<>)];

    private static IEnumerable<Type> ExploredTypes =>
        typeof(ExploresConcurrencyOfAttribute).Assembly
            .GetTypes()
            .SelectMany(type => type.GetCustomAttributes<ExploresConcurrencyOfAttribute>())
            .SelectMany(attribute => attribute.Explored);

    private static IEnumerable<Type> PlatformTypes =>
        PlatformArchitecture.PlatformAssemblies
            .SelectMany(assembly => assembly.GetTypes())
            .Where(type => type.GetCustomAttribute<CompilerGeneratedAttribute>() is null);

    [Fact]
    public void No_platform_type_guards_its_state_with_a_lock_coyote_cannot_control()
    {
        var uncontrolledLocks = PlatformTypes
            .SelectMany(type => type.GetFields(DeclaredFields).Where(field => field.FieldType == typeof(Lock)).Select(field => $"{type.FullName}.{field.Name}"));

        uncontrolledLocks.ShouldBeEmpty();
    }

    [Fact]
    public void No_type_explored_by_coyote_initializes_shared_state_through_a_lazy_whose_lock_coyote_cannot_control()
    {
        var lazyFields = ExploredTypes
            .SelectMany(type => type.GetFields(DeclaredFields).Where(field => HoldsLazy(field.FieldType)).Select(field => $"{type.FullName}.{field.Name}"));

        lazyFields.ShouldBeEmpty();
    }

    [Fact]
    public void Every_platform_type_sharing_state_between_threads_is_explored_by_a_coyote_scenario()
    {
        var explored = ExploredTypes.ToHashSet();

        var unexplored = PlatformTypes
            .Where(type => !type.IsAssignableTo(typeof(Orleans.Grain)) && type.GetFields(DeclaredFields).Any(GuardsSharedState))
            .Where(type => !explored.Contains(type))
            .Select(type => type.FullName);

        explored.ShouldNotBeEmpty();
        unexplored.ShouldBeEmpty();
    }

    private static bool HoldsLazy(Type type) =>
        (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Lazy<>))
        || (type.IsGenericType && type.GetGenericArguments().Any(HoldsLazy));

    private static bool GuardsSharedState(FieldInfo field) =>
        field.IsInitOnly
        && (Guards.Contains(field.FieldType)
            || (field.FieldType.IsGenericType && ConcurrentCollections.Contains(field.FieldType.GetGenericTypeDefinition())));
}
