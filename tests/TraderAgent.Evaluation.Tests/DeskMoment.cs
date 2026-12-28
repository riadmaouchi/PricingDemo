using TraderAgent.Adapters.Readings;
using TraderAgent.UseCases;

namespace TraderAgent.Evaluation.Tests;

public sealed class DeskMoment(DateTimeOffset now)
{
    private readonly Dictionary<string, object> readings = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<Guid, ControlledRequest> requests = [];
    private readonly Dictionary<(string UnderlyingSymbol, DateOnly ExpiryDate), HeldMarks> marks = [];
    private readonly List<RequestLine> blotter = [];

    public DateTimeOffset Now { get; } = now;

    public bool IsHalted { get; private set; }

    public DeskMoment Spot(SpotReading spot) => Tells($"describe_spot {spot.UnderlyingSymbol}", spot);

    public DeskMoment Venues(string underlyingSymbol, params IReadOnlyList<VenueReading> venues) => Tells($"describe_venues {underlyingSymbol}", venues);

    public DeskMoment ChainInputs(ChainInputsReading inputs) => Tells($"describe_chain_inputs {inputs.UnderlyingSymbol} {inputs.ExpiryDate:yyyy-MM-dd}", inputs);

    public DeskMoment Calendar(EconomicCalendarReading calendar) => Tells("describe_economic_calendar", calendar);

    public DeskMoment Result(params IReadOnlyList<UnderlyingResultLine> results) => Tells("describe_desk_result", results);

    public DeskMoment Positions(PositionsReading positions) => Tells($"describe_positions {positions.UnderlyingSymbol}", positions);

    public DeskMoment Announcements(string underlyingSymbol, VenueAnnouncementsReading announcements) => Tells($"describe_venue_announcements {underlyingSymbol}", announcements);

    public DeskMoment Desk(DeskReading desk)
    {
        IsHalted = desk.IsHalted;
        return Tells("describe_desk", desk);
    }

    public DeskMoment Marks(DeskMarksReading held, long version)
    {
        marks[(held.UnderlyingSymbol, held.ExpiryDate)] = new HeldMarks(version, (decimal)held.AtTheMoneyShift, (decimal)held.SkewShift);
        return Tells($"describe_desk_marks {held.UnderlyingSymbol} {held.ExpiryDate:yyyy-MM-dd}", held);
    }

    public DeskMoment Request(RequestPricingReading pricing)
    {
        var isPriced = pricing.Request.Status == "Streaming";
        var isPulled = pricing.Request.Status == "Pulled";
        requests[pricing.Request.RequestId] = new ControlledRequest(
            pricing.LatestDecisions.Count,
            pricing.PricingMode == "Automatic",
            pricing.HalfSpreadInTicks,
            pricing.VolatilityShiftInPoints,
            CanBePulled: isPriced,
            CanBeResumed: isPulled,
            CanBePriced: isPriced || isPulled);
        blotter.Add(pricing.Request);
        return Tells($"describe_request_pricing {pricing.Request.RequestId}", pricing);
    }

    public object? ReadingOf(string reading, IEnumerable<string> subjects)
    {
        var asked = string.Join(' ', [reading, .. subjects]);
        return asked == "describe_requests" ? blotter : readings.GetValueOrDefault(asked);
    }

    public ControlledRequest? RequestHeld(Guid requestId) => requests.GetValueOrDefault(requestId);

    public HeldMarks? MarksHeld(string underlyingSymbol, DateOnly expiryDate) => marks.GetValueOrDefault((underlyingSymbol, expiryDate));

    private DeskMoment Tells(string asked, object reading)
    {
        readings[asked] = reading;
        return this;
    }
}
