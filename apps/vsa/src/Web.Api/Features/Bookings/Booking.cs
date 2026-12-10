using Web.Api.Common;
using Web.Api.Features.Rooms;

namespace Web.Api.Features.Bookings;

public sealed class Booking
{
    private Booking()
    {
    }

    public Guid Id { get; private set; }

    public Guid RoomId { get; private set; }

    public Guid MemberId { get; private set; }

    public DateTime Start { get; private set; }

    public DateTime End { get; private set; }

    public int Attendees { get; private set; }

    public BookingStatus Status { get; private set; }

    public decimal TotalPrice { get; private set; }

    public DateTime CreatedAt { get; private set; }

    public DateTime? CancelledAt { get; private set; }

    public static Result<Booking> Reserve(
        Room room,
        Guid memberId,
        DateTime start,
        DateTime end,
        int attendees,
        DateTime utcNow)
    {
        if (!room.IsActive)
        {
            return Result.Failure<Booking>(BookingErrors.RoomInactive(room.Id));
        }

        if (start <= utcNow)
        {
            return Result.Failure<Booking>(BookingErrors.StartInPast);
        }

        if (attendees > room.Capacity)
        {
            return Result.Failure<Booking>(BookingErrors.CapacityExceeded(room.Capacity));
        }

        return new Booking
        {
            Id = Guid.NewGuid(),
            RoomId = room.Id,
            MemberId = memberId,
            Start = start,
            End = end,
            Attendees = attendees,
            Status = BookingStatus.Confirmed,
            TotalPrice = BookingPolicy.CalculatePrice(room.HourlyRate, start, end),
            CreatedAt = utcNow
        };
    }

    public Result Cancel(DateTime utcNow)
    {
        if (Status == BookingStatus.Cancelled)
        {
            return Result.Failure(BookingErrors.AlreadyCancelled(Id));
        }

        if (Start <= utcNow)
        {
            return Result.Failure(BookingErrors.AlreadyStarted(Id));
        }

        Status = BookingStatus.Cancelled;
        CancelledAt = utcNow;

        return Result.Success();
    }
}
