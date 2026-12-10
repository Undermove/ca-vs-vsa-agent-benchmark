using Application.Abstractions.Data;
using Application.Abstractions.Messaging;
using Domain.Members;
using Microsoft.EntityFrameworkCore;
using SharedKernel;

namespace Application.Bookings.GetByMember;

internal sealed class GetMemberBookingsQueryHandler(IApplicationDbContext context)
    : IQueryHandler<GetMemberBookingsQuery, List<BookingResponse>>
{
    public async Task<Result<List<BookingResponse>>> Handle(
        GetMemberBookingsQuery query,
        CancellationToken cancellationToken)
    {
        if (!await context.Members.AnyAsync(m => m.Id == query.MemberId, cancellationToken))
        {
            return Result.Failure<List<BookingResponse>>(MemberErrors.NotFound(query.MemberId));
        }

        List<BookingResponse> bookings = await context.Bookings
            .AsNoTracking()
            .Where(b => b.MemberId == query.MemberId)
            .OrderBy(b => b.Start)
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
            .ToListAsync(cancellationToken);

        return bookings;
    }
}
