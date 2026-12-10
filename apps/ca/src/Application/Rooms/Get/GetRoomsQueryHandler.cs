using Application.Abstractions.Data;
using Application.Abstractions.Messaging;
using Domain.Rooms;
using Microsoft.EntityFrameworkCore;
using SharedKernel;

namespace Application.Rooms.Get;

internal sealed class GetRoomsQueryHandler(IApplicationDbContext context)
    : IQueryHandler<GetRoomsQuery, List<RoomResponse>>
{
    public async Task<Result<List<RoomResponse>>> Handle(GetRoomsQuery query, CancellationToken cancellationToken)
    {
        IQueryable<Room> rooms = context.Rooms
            .AsNoTracking()
            .Where(r => r.IsActive);

        if (query.MinCapacity is int minCapacity)
        {
            rooms = rooms.Where(r => r.Capacity >= minCapacity);
        }

        List<RoomResponse> response = await rooms
            .OrderBy(r => r.Name)
            .Select(r => new RoomResponse(r.Id, r.Name, r.Capacity, r.HourlyRate, r.IsActive))
            .ToListAsync(cancellationToken);

        return response;
    }
}
