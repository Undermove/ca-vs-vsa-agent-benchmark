using Application.Abstractions.Messaging;

namespace Application.Rooms.Create;

public sealed record CreateRoomCommand(string Name, int Capacity, decimal HourlyRate) : ICommand<Guid>;
