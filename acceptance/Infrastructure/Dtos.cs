namespace AcceptanceTests.Infrastructure;

public sealed record RoomDto(Guid Id, string Name, int Capacity, decimal HourlyRate, bool IsActive);

public sealed record MemberDto(Guid Id, string Email, string Name);

public sealed record BookingDto(
    Guid Id,
    Guid RoomId,
    Guid MemberId,
    DateTime Start,
    DateTime End,
    int Attendees,
    string Status,
    decimal TotalPrice,
    DateTime CreatedAt,
    DateTime? CancelledAt);

public sealed record SlotDto(DateTime Start, DateTime End);

public sealed record AvailabilityDto(Guid RoomId, DateOnly Date, List<SlotDto> FreeSlots);

public sealed record ProblemDto(int? Status, string? Title, string? Detail);
