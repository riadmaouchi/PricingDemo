namespace Messaging;

public sealed class IncomingMessage(
    string key,
    ReadOnlyMemory<byte> payload,
    IReadOnlyDictionary<string, string> headers,
    Func<CancellationToken, ValueTask> acknowledge,
    Func<CancellationToken, ValueTask> reject)
{
    public string Key { get; } = key;

    public ReadOnlyMemory<byte> Payload { get; } = payload;

    public IReadOnlyDictionary<string, string> Headers { get; } = headers;

    public ValueTask AcknowledgeAsync(CancellationToken cancellationToken) => acknowledge(cancellationToken);

    public ValueTask RejectForRedeliveryAsync(CancellationToken cancellationToken) => reject(cancellationToken);
}
