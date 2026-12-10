using Application.Abstractions.Data;
using Application.Abstractions.Messaging;
using Domain.Rooms;
using Microsoft.EntityFrameworkCore;
using SharedKernel;

namespace Application.Rooms.Update;

internal sealed class UpdateRoomCommandHandler(IApplicationDbContext context)
    : ICommandHandler<UpdateRoomCommand>
{
    public async Task<Result> Handle(UpdateRoomCommand command, CancellationToken cancellationToken)
    {
        Room? room = await context.Rooms
            .SingleOrDefaultAsync(r => r.Id == command.RoomId, cancellationToken);

        if (room is null)
        {
            return Result.Failure(RoomErrors.NotFound(command.RoomId));
        }

        string normalizedName = command.Name.Trim().ToUpperInvariant();

#pragma warning disable CA1304, CA1311, CA1862 // EF Core translates ToUpper() to SQL upper().
        bool nameTaken = await context.Rooms
            .AnyAsync(r => r.Id != command.RoomId && r.Name.ToUpper() == normalizedName, cancellationToken);
#pragma warning restore CA1304, CA1311, CA1862

        if (nameTaken)
        {
            return Result.Failure(RoomErrors.NameNotUnique);
        }

        room.Update(command.Name, command.Capacity, command.HourlyRate);

        await context.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
