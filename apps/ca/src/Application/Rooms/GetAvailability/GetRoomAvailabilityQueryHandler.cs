using Application.Abstractions.Data;
using Application.Abstractions.Messaging;
using Domain.Bookings;
using Domain.Rooms;
using Microsoft.EntityFrameworkCore;
using SharedKernel;

namespace Application.Rooms.GetAvailability;

internal sealed class GetRoomAvailabilityQueryHandler(IApplicationDbContext context)
    : IQueryHandler<GetRoomAvailabilityQuery, RoomAvailabilityResponse>
{
    public async Task<Result<RoomAvailabilityResponse>> Handle(
        GetRoomAvailabilityQuery query,
        CancellationToken cancellationToken)
    {
        Room? room = await context.Rooms
            .AsNoTracking()
            .SingleOrDefaultAsync(r => r.Id == query.RoomId, cancellationToken);

        if (room is null)
        {
            return Result.Failure<RoomAvailabilityResponse>(RoomErrors.NotFound(query.RoomId));
        }

        if (!room.IsActive)
        {
            return new RoomAvailabilityResponse(room.Id, query.Date, []);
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

        List<TimeSlotResponse> freeSlots = [];
        DateTime cursor = opensAt;

        foreach (var booking in bookings)
        {
            if (booking.Start > cursor)
            {
                freeSlots.Add(new TimeSlotResponse(cursor, booking.Start));
            }

            if (booking.End > cursor)
            {
                cursor = booking.End;
            }
        }

        if (cursor < closesAt)
        {
            freeSlots.Add(new TimeSlotResponse(cursor, closesAt));
        }

        return new RoomAvailabilityResponse(room.Id, query.Date, freeSlots);
    }
}
