using System.Text;
using RabbitMQ.Client;

namespace Messaging.RabbitMq;

public static class RabbitMqMessageProperties
{
    private const string MessageKeyHeader = "message-key";
    private const string EndOfHistoryHeader = "history-read-until";

    public static BasicProperties Of(OutgoingMessage message)
    {
        var headers = message.Headers.ToDictionary(header => header.Key, header => (object?)header.Value);
        headers[MessageKeyHeader] = message.Key;
        return new BasicProperties
        {
            MessageId = message.MessageId,
            Persistent = message.Topic.Guarantee == DeliveryGuarantee.Durable,
            Headers = headers,
        };
    }

    public static BasicProperties EndOfHistory(string reading) => new()
    {
        Persistent = true,
        Headers = new Dictionary<string, object?> { [EndOfHistoryHeader] = reading },
    };

    public static string? HistoryReadUntil(IReadOnlyBasicProperties properties) =>
        TextHeadersOf(properties).GetValueOrDefault(EndOfHistoryHeader);

    public static string KeyOf(IReadOnlyBasicProperties properties) =>
        TextHeadersOf(properties).GetValueOrDefault(MessageKeyHeader, string.Empty);

    public static Dictionary<string, string> TextHeadersOf(IReadOnlyBasicProperties properties)
    {
        var headers = new Dictionary<string, string>();
        foreach (var (name, value) in properties.Headers ?? new Dictionary<string, object?>())
        {
            if (value is byte[] text)
            {
                headers[name] = Encoding.UTF8.GetString(text);
            }
            else if (value is string alreadyText)
            {
                headers[name] = alreadyText;
            }
        }

        return headers;
    }

    public static BasicProperties CopiedFromHistory(IReadOnlyBasicProperties properties) => new()
    {
        MessageId = properties.MessageId,
        Persistent = true,
        Headers = TextHeadersOf(properties).ToDictionary(header => header.Key, header => (object?)header.Value),
    };
}
