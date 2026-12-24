namespace TraderAgent.Adapters.Readings;

public sealed class ReadingUnavailableException : Exception
{
    public ReadingUnavailableException()
    {
    }

    public ReadingUnavailableException(string message)
        : base(message)
    {
    }

    public ReadingUnavailableException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
