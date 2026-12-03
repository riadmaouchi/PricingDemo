namespace Concurrency.Scenarios;

[AttributeUsage(AttributeTargets.Class)]
public sealed class ExploresConcurrencyOfAttribute(params Type[] explored) : Attribute
{
    public IReadOnlyList<Type> Explored { get; } = explored;
}
