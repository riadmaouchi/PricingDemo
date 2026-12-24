using System.Globalization;
using System.Text;
using Instruments.Contracts.Products;

namespace Gateway.Tests.DeskWire;

public sealed class OptionProductsOfTheDeskTests
{
    private static readonly string GeneratedFile = Path.Combine(DeskWireTypesTests.RepositoryRoot(), "web", "packages", "desk-kit", "src", "wire", "optionProducts.generated.ts");

    [Fact]
    public void The_desk_knows_the_expiry_time_of_every_product_the_instruments_publish()
    {
        var generated = TypeScriptOf(OptionProducts.CryptoOption, OptionProducts.NamedByUnderlying);
        if (Environment.GetEnvironmentVariable("UPDATE_DESK_WIRE") == "1")
        {
            File.WriteAllText(GeneratedFile, generated);
        }

        File.Exists(GeneratedFile).ShouldBeTrue($"{GeneratedFile} is missing");
        File.ReadAllText(GeneratedFile).ShouldBe(
            generated,
            "the option products of the desk are out of date: UPDATE_DESK_WIRE=1 dotnet test tests/Gateway.Tests -- --filter-class \"*OptionProductsOfTheDeskTests\"");
    }

    private static string TypeScriptOf(OptionProduct unnamed, IReadOnlyDictionary<string, OptionProduct> named)
    {
        var source = new StringBuilder()
            .Append("export type OptionProduct = { expiryTime: string; timeZone: string };\n\n")
            .Append(CultureInfo.InvariantCulture, $"export const productOfUnnamedUnderlyings: OptionProduct = {LiteralOf(unnamed)};\n\n")
            .Append("export const productsByUnderlying: Readonly<Record<string, OptionProduct>> = {\n");
        foreach (var (underlyingSymbol, product) in named.OrderBy(entry => entry.Key, StringComparer.Ordinal))
        {
            source.Append(CultureInfo.InvariantCulture, $"  {underlyingSymbol}: {LiteralOf(product)},\n");
        }

        return source.Append("};\n").ToString();
    }

    private static string LiteralOf(OptionProduct product) =>
        string.Create(CultureInfo.InvariantCulture, $"{{ expiryTime: \"{product.ExpiryTime:HH\\:mm}\", timeZone: \"{product.TimeZone}\" }}");
}
