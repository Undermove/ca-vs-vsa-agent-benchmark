using Microsoft.EntityFrameworkCore;
using Web.Api.Common;
using Web.Api.Common.Endpoints;
using Web.Api.Common.Extensions;
using Web.Api.Common.Messaging;
using Web.Api.Database;
using Web.Api.Features.Bookings;

namespace Web.Api.Features.Rooms;

public static class GetRoomAvailability
{
    public sealed record Query(Guid RoomId, DateOnly Date) : IQuery<Response>;

    public sealed record Response(Guid RoomId, DateOnly Date, List<TimeSlot> FreeSlots);

    public sealed record TimeSlot(DateTime Start, DateTime End);

    internal sealed class Handler(ApplicationDbContext context) : IQueryHandler<Query, Response>
    {
        public async Task<Result<Response>> Handle(Query query, CancellationToken cancellationToken)
        {
            Room? room = await context.Rooms
                .AsNoTracking()
                .SingleOrDefaultAsync(r => r.Id == query.RoomId, cancellationToken);

            if (room is null)
            {
                return Result.Failure<Response>(RoomErrors.NotFound(query.RoomId));
            }

            if (!room.IsActive)
            {
                return new Response(room.Id, query.Date, []);
            }

            var opensAt = query.Date.ToDateTime(BookingPolicy.OpensAt, DateTimeKind.Utc);
            var closesAt = query.Date.ToDateTime(BookingPolicy.ClosesAt, DateTimeKind.Utc);

            var bookings = await context.Bookings
                .AsNoTracking()
                .Where(b => b.RoomId == room.Id &&
                            b.Status == BookingStatus.Confirmed &&
                            b.Start < closesAt &&
                            b.End > opensAt)
                .OrderBy(b => b.Start)
                .Select(b => new { b.Start, b.End })
                .ToListAsync(cancellationToken);

            List<TimeSlot> freeSlots = [];
            DateTime cursor = opensAt;

            foreach (var booking in bookings)
            {
                if (booking.Start > cursor)
                {
                    freeSlots.Add(new TimeSlot(cursor, booking.Start));
                }

                if (booking.End > cursor)
                {
                    cursor = booking.End;
                }
            }

            if (cursor < closesAt)
            {
                freeSlots.Add(new TimeSlot(cursor, closesAt));
            }

            return new Response(room.Id, query.Date, freeSlots);
        }
    }

    public sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app)
        {
            app.MapGet("rooms/{roomId:guid}/availability", async (
                Guid roomId,
                DateOnly date,
                IQueryHandler<Query, Response> handler,
                CancellationToken cancellationToken) =>
            {
                Result<Response> result = await handler.Handle(new Query(roomId, date), cancellationToken);

                return result.Match(Results.Ok, CustomResults.Problem);
            })
            .WithTags(Tags.Rooms);
        }
    }
}
