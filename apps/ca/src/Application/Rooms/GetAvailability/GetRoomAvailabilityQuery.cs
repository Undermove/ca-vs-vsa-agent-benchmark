using Application.Abstractions.Messaging;

namespace Application.Rooms.GetAvailability;

public sealed record GetRoomAvailabilityQuery(Guid RoomId, DateOnly Date) : IQuery<RoomAvailabilityResponse>;
