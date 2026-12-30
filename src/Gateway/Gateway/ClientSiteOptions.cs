namespace Gateway;

public sealed class ClientSiteOptions
{
    public const string Section = "ClientSite";

    public bool ShowsVenueQuotes { get; set; }

    public bool OffersApi { get; set; }

    public bool OffersSimpleMode { get; set; } = true;
}
