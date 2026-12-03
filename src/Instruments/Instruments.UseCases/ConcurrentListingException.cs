namespace Instruments.UseCases;

public sealed class ConcurrentListingException(Exception innerException)
    : Exception("Another instance listed the same contracts at the same time.", innerException);
