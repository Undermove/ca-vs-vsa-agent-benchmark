using Application.Abstractions.Messaging;

namespace Application.Rooms.Deactivate;

public sealed record DeactivateRoomCommand(Guid RoomId) : ICommand;
