using Application.Abstractions.Data;
using Application.Abstractions.Messaging;
using Domain.Bookings;
using Domain.Rooms;
using Microsoft.EntityFrameworkCore;
using SharedKernel;

namespace Application.Rooms.Deactivate;

internal sealed class DeactivateRoomCommandHandler(
    IApplicationDbContext context,
    TimeProvider timeProvider)
    : ICommandHandler<DeactivateRoomCommand>
{
    public async Task<Result> Handle(DeactivateRoomCommand command, CancellationToken cancellationToken)
    {
        Room? room = await context.Rooms
            .SingleOrDefaultAsync(r => r.Id == command.RoomId, cancellationToken);

        if (room is null)
        {
            return Result.Failure(RoomErrors.NotFound(command.RoomId));
        }

        DateTime utcNow = timeProvider.GetUtcNow().UtcDateTime;

        bool hasUpcomingBookings = await context.Bookings
            .AnyAsync(
                b => b.RoomId == room.Id &&
                     b.Status == BookingStatus.Confirmed &&
                     b.End > utcNow,
                cancellationToken);

        if (room.IsActive && hasUpcomingBookings)
        {
            return Result.Failure(RoomErrors.HasUpcomingBookings(room.Id));
        }

        Result result = room.Deactivate();

        if (result.IsFailure)
        {
            return result;
        }

        await context.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
