using Orleans.Storage;

namespace Pricing.Grains.Tests;

public sealed class ReadBackGrainStorageSerializer(IGrainStorageSerializer serializer) : IGrainStorageSerializer
{
    public BinaryData Serialize<T>(T? input)
    {
        var written = serializer.Serialize(input);
        try
        {
            serializer.Deserialize<T>(written);
        }
        catch (Exception unreadable)
        {
            throw new InvalidOperationException($"{typeof(T).Name} was written in a form a restarted grain cannot read: {unreadable.Message}");
        }

        return written;
    }

    public T? Deserialize<T>(BinaryData input) => serializer.Deserialize<T>(input);
}
