using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using MarketNews.Contracts.Grpc;
using MarketNews.UseCases;

namespace MarketNews.Api;

public sealed class GrpcEconomicCalendarService(ReadEconomicCalendar calendar) : EconomicCalendarService.EconomicCalendarServiceBase
{
    public override async Task<ListScheduledEventsResponse> ListScheduledEvents(ListScheduledEventsRequest request, ServerCallContext context)
    {
        if (request.From is null || request.Before is null)
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "Both ends of the period are required."));
        }

        try
        {
            var events = await calendar.ScheduledAsync(request.From.ToDateTimeOffset(), request.Before.ToDateTimeOffset(), context.CancellationToken);
            return new ListScheduledEventsResponse
            {
                Events = { events.Select(planned => new ScheduledEvent { Kind = planned.Kind.ToString(), ScheduledAt = Timestamp.FromDateTimeOffset(planned.ScheduledAt) }) },
            };
        }
        catch (ArgumentOutOfRangeException refused)
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, refused.Message));
        }
    }
}
