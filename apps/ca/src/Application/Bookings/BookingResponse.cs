using Domain.Bookings;

namespace Application.Bookings;

public sealed record BookingResponse(
    Guid Id,
    Guid RoomId,
    Guid MemberId,
    DateTime Start,
    DateTime End,
    int Attendees,
    BookingStatus Status,
    decimal TotalPrice,
    DateTime CreatedAt,
    DateTime? CancelledAt);
