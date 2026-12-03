namespace Instruments.Adapters.Catalogs;

public static class CatalogFeatureFlags
{
    public static string VenueCatalogEnabled(string venueName) => $"instruments-catalog-{venueName}-enabled";
}
