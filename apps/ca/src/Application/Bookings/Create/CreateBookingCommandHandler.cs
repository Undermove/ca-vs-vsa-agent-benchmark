using Application.Abstractions.Data;
using Application.Abstractions.Messaging;
using Domain.Bookings;
using Domain.Members;
using Domain.Rooms;
using Microsoft.EntityFrameworkCore;
using SharedKernel;

namespace Application.Bookings.Create;

internal sealed class CreateBookingCommandHandler(
    IApplicationDbContext context,
    TimeProvider timeProvider)
    : ICommandHandler<CreateBookingCommand, Guid>
{
    public async Task<Result<Guid>> Handle(CreateBookingCommand command, CancellationToken cancellationToken)
    {
        Room? room = await context.Rooms
            .AsNoTracking()
            .SingleOrDefaultAsync(r => r.Id == command.RoomId, cancellationToken);

        if (room is null)
        {
            return Result.Failure<Guid>(RoomErrors.NotFound(command.RoomId));
        }

        if (!await context.Members.AnyAsync(m => m.Id == command.MemberId, cancellationToken))
        {
            return Result.Failure<Guid>(MemberErrors.NotFound(command.MemberId));
        }

        Result<Booking> result = Booking.Reserve(
            room,
            command.MemberId,
            command.Start,
            command.End,
            command.Attendees,
            timeProvider.GetUtcNow().UtcDateTime);

        if (result.IsFailure)
        {
            return Result.Failure<Guid>(result.Error);
        }

        bool overlaps = await context.Bookings
            .AnyAsync(
                b => b.RoomId == command.RoomId &&
                     b.Status == BookingStatus.Confirmed &&
                     b.Start <= command.End &&
                     b.End >= command.Start,
                cancellationToken);

        if (overlaps)
        {
            return Result.Failure<Guid>(BookingErrors.Overlap);
        }

        context.Bookings.Add(result.Value);

        await context.SaveChangesAsync(cancellationToken);

        return result.Value.Id;
    }
}
