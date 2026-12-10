using Application.Abstractions.Messaging;

namespace Application.Rooms.GetById;

public sealed record GetRoomByIdQuery(Guid RoomId) : IQuery<RoomResponse>;
