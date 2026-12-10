namespace Application.Rooms;

public sealed record RoomResponse(
    Guid Id,
    string Name,
    int Capacity,
    decimal HourlyRate,
    bool IsActive);
