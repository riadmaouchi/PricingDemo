using System.Globalization;
using System.Text;
using Instruments.Contracts.Products;

namespace Gateway.Tests.DeskWire;

public sealed class OptionProductsOfTheDeskTests
{
    private static readonly string WireDirectory = Path.Combine(DeskWireTypesTests.RepositoryRoot(), "web", "packages", "desk-kit", "src", "wire");
    private static readonly string GeneratedFile = Path.Combine(WireDirectory, "optionProducts.generated.ts");
    private static readonly string GeneratedSessionsFile = Path.Combine(WireDirectory, "tradingSessions.generated.ts");

    private static readonly DateOnly FirstDayTheDeskKnows = new(2026, 12, 1);
    private static readonly DateOnly NoDayKnownFrom = new(2030, 1, 1);

    [Fact]
    public void The_desk_knows_the_expiry_time_of_every_product_the_instruments_publish()
    {
        ShouldBeUpToDate(GeneratedFile, TypeScriptOf(OptionProducts.CryptoOption, OptionProducts.NamedByUnderlying));
    }

    [Fact]
    public void The_desk_knows_the_trading_session_of_every_product_with_a_calendar()
    {
        ShouldBeUpToDate(GeneratedSessionsFile, SessionsTypeScriptOf(OptionProducts.NamedByUnderlying));
    }

    private static void ShouldBeUpToDate(string file, string generated)
    {
        if (Environment.GetEnvironmentVariable("UPDATE_DESK_WIRE") == "1")
        {
            File.WriteAllText(file, generated);
        }

        File.Exists(file).ShouldBeTrue($"{file} is missing");
        File.ReadAllText(file).ShouldBe(
            generated,
            "the option products of the desk are out of date: UPDATE_DESK_WIRE=1 dotnet test tests/Gateway.Tests -- --filter-class \"*OptionProductsOfTheDeskTests\"");
    }

    private static string TypeScriptOf(OptionProduct unnamed, IReadOnlyDictionary<string, OptionProduct> named)
    {
        var source = new StringBuilder()
            .Append("export type OptionProduct = {\n  expiryTime: string;\n  timeZone: string;\n  expiryTimeOnShortDays?: string;\n  shortDays?: readonly string[];\n  contractMultiplier?: number;\n};\n\n")
            .Append(CultureInfo.InvariantCulture, $"export const productOfUnnamedUnderlyings: OptionProduct = {LiteralOf(unnamed)};\n\n")
            .Append("export const productsByUnderlying: Readonly<Record<string, OptionProduct>> = {\n");
        foreach (var (underlyingSymbol, product) in named.OrderBy(entry => entry.Key, StringComparer.Ordinal))
        {
            source.Append(CultureInfo.InvariantCulture, $"  {underlyingSymbol}: {LiteralOf(product)},\n");
        }

        return source.Append("};\n").ToString();
    }

    private static string LiteralOf(OptionProduct product)
    {
        var expiry = string.Create(CultureInfo.InvariantCulture, $"expiryTime: \"{product.ExpiryTime:HH\\:mm}\", timeZone: \"{product.TimeZone}\"{(product.ContractMultiplier == 1m ? "" : string.Create(CultureInfo.InvariantCulture, $", contractMultiplier: {product.ContractMultiplier}"))}");
        if (product.Calendar is not { } calendar)
        {
            return $"{{ {expiry} }}";
        }

        return string.Create(CultureInfo.InvariantCulture, $"{{ {expiry}, expiryTimeOnShortDays: \"{calendar.ClosesOnShortDays:HH\\:mm}\", shortDays: [{LiteralOf(DaysTheDeskKnows().Where(calendar.IsShortDay))}] }}");
    }

    private static string SessionsTypeScriptOf(IReadOnlyDictionary<string, OptionProduct> named)
    {
        var source = new StringBuilder()
            .Append("export type TradingSession = {\n  timeZone: string;\n  opens: string;\n  closes: string;\n  closesOnShortDays: string;\n  shortDays: readonly string[];\n  holidays: readonly string[];\n};\n\n")
            .Append("export const tradingSessionsByUnderlying: Readonly<Record<string, TradingSession>> = {\n");
        foreach (var (underlyingSymbol, product) in named.OrderBy(entry => entry.Key, StringComparer.Ordinal))
        {
            if (product.Calendar is { } calendar)
            {
                source.Append(CultureInfo.InvariantCulture, $"  {underlyingSymbol}: {{ timeZone: \"{product.TimeZone}\", opens: \"{calendar.Opens:HH\\:mm}\", closes: \"{calendar.Closes:HH\\:mm}\", closesOnShortDays: \"{calendar.ClosesOnShortDays:HH\\:mm}\", shortDays: [{LiteralOf(DaysTheDeskKnows().Where(calendar.IsShortDay))}], holidays: [{LiteralOf(DaysTheDeskKnows().Where(date => IsHoliday(calendar, date)))}] }},\n");
            }
        }

        return source.Append("};\n").ToString();
    }

    private static bool IsHoliday(ITradingCalendar calendar, DateOnly date) =>
        date.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday) && !calendar.IsTradingDay(date);

    private static string LiteralOf(IEnumerable<DateOnly> dates) =>
        string.Join(", ", dates.Select(date => string.Create(CultureInfo.InvariantCulture, $"\"{date:yyyy-MM-dd}\"")));

    private static IEnumerable<DateOnly> DaysTheDeskKnows()
    {
        for (var date = FirstDayTheDeskKnows; date < NoDayKnownFrom; date = date.AddDays(1))
        {
            yield return date;
        }
    }
}
