using Application.Abstractions.Messaging;

namespace Application.Bookings.GetById;

public sealed record GetBookingByIdQuery(Guid BookingId) : IQuery<BookingResponse>;
