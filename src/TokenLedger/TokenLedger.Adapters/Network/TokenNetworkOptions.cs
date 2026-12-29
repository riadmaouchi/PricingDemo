using System.ComponentModel.DataAnnotations;

namespace TokenLedger.Adapters.Network;

public sealed class TokenNetworkOptions
{
    public const string SectionName = "TokenNetwork";
    public const int ShortestSecret = 32;

    [Required]
    public Uri? Address { get; init; }

    [Required]
    [MinLength(ShortestSecret)]
    public string SignerSecret { get; init; } = string.Empty;
}
