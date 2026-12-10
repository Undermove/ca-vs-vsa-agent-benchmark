using Application.Abstractions.Messaging;

namespace Application.Bookings.Create;

public sealed record CreateBookingCommand(
    Guid RoomId,
    Guid MemberId,
    DateTime Start,
    DateTime End,
    int Attendees) : ICommand<Guid>;
