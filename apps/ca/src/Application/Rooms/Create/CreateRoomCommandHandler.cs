using Application.Abstractions.Data;
using Application.Abstractions.Messaging;
using Domain.Rooms;
using Microsoft.EntityFrameworkCore;
using SharedKernel;

namespace Application.Rooms.Create;

internal sealed class CreateRoomCommandHandler(IApplicationDbContext context)
    : ICommandHandler<CreateRoomCommand, Guid>
{
    public async Task<Result<Guid>> Handle(CreateRoomCommand command, CancellationToken cancellationToken)
    {
        string normalizedName = command.Name.Trim().ToUpperInvariant();

#pragma warning disable CA1304, CA1311, CA1862 // EF Core translates ToUpper() to SQL upper().
        bool nameTaken = await context.Rooms
            .AnyAsync(r => r.Name.ToUpper() == normalizedName, cancellationToken);
#pragma warning restore CA1304, CA1311, CA1862

        if (nameTaken)
        {
            return Result.Failure<Guid>(RoomErrors.NameNotUnique);
        }

        var room = Room.Create(command.Name, command.Capacity, command.HourlyRate);

        context.Rooms.Add(room);

        await context.SaveChangesAsync(cancellationToken);

        return room.Id;
    }
}
