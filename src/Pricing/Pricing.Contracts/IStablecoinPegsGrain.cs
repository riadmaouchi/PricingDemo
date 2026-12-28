namespace Pricing.Contracts;

[Alias("Pricing.IStablecoinPegsGrain")]
public interface IStablecoinPegsGrain : IGrainWithStringKey
{
    const string Key = "stablecoin-pegs";

    [Alias("DescribePegs")]
    Task<StablecoinPegReading[]> DescribePegsAsync();
}
