using Application.Abstractions.Messaging;

namespace Application.Rooms.Update;

public sealed record UpdateRoomCommand(Guid RoomId, string Name, int Capacity, decimal HourlyRate) : ICommand;
