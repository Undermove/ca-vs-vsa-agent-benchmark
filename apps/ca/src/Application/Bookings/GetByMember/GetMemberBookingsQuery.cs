using Application.Abstractions.Messaging;

namespace Application.Bookings.GetByMember;

public sealed record GetMemberBookingsQuery(Guid MemberId) : IQuery<List<BookingResponse>>;
