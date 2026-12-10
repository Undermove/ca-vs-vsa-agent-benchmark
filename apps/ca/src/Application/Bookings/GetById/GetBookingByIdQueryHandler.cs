using Application.Abstractions.Data;
using Application.Abstractions.Messaging;
using Domain.Bookings;
using Microsoft.EntityFrameworkCore;
using SharedKernel;

namespace Application.Bookings.GetById;

internal sealed class GetBookingByIdQueryHandler(IApplicationDbContext context)
    : IQueryHandler<GetBookingByIdQuery, BookingResponse>
{
    public async Task<Result<BookingResponse>> Handle(GetBookingByIdQuery query, CancellationToken cancellationToken)
    {
        BookingResponse? booking = await context.Bookings
            .AsNoTracking()
            .Where(b => b.Id == query.BookingId)
            .Select(b => new BookingResponse(
                b.Id,
                b.RoomId,
                b.MemberId,
                b.Start,
                b.End,
                b.Attendees,
                b.Status,
                b.TotalPrice,
                b.CreatedAt,
                b.CancelledAt))
            .SingleOrDefaultAsync(cancellationToken);

        if (booking is null)
        {
            return Result.Failure<BookingResponse>(BookingErrors.NotFound(query.BookingId));
        }

        return booking;
    }
}
