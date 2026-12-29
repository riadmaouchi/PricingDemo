namespace Quoting.Grains;

public interface IRequestMemory
{
    KeptRequest? Recall();

    Task KeepAsync(KeptRequest request);
}

public enum RequestMemoryKind
{
    Journal,
    Snapshot,
}
