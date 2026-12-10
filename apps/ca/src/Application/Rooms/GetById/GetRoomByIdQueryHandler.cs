using Application.Abstractions.Data;
using Application.Abstractions.Messaging;
using Domain.Rooms;
using Microsoft.EntityFrameworkCore;
using SharedKernel;

namespace Application.Rooms.GetById;

internal sealed class GetRoomByIdQueryHandler(IApplicationDbContext context)
    : IQueryHandler<GetRoomByIdQuery, RoomResponse>
{
    public async Task<Result<RoomResponse>> Handle(GetRoomByIdQuery query, CancellationToken cancellationToken)
    {
        RoomResponse? room = await context.Rooms
            .AsNoTracking()
            .Where(r => r.Id == query.RoomId)
            .Select(r => new RoomResponse(r.Id, r.Name, r.Capacity, r.HourlyRate, r.IsActive))
            .SingleOrDefaultAsync(cancellationToken);

        if (room is null)
        {
            return Result.Failure<RoomResponse>(RoomErrors.NotFound(query.RoomId));
        }

        return room;
    }
}
