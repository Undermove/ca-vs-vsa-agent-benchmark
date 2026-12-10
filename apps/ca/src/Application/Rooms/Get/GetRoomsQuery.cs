using Application.Abstractions.Messaging;

namespace Application.Rooms.Get;

public sealed record GetRoomsQuery(int? MinCapacity) : IQuery<List<RoomResponse>>;
