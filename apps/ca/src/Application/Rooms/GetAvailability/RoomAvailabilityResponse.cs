namespace Application.Rooms.GetAvailability;

public sealed record RoomAvailabilityResponse(Guid RoomId, DateOnly Date, List<TimeSlotResponse> FreeSlots);

public sealed record TimeSlotResponse(DateTime Start, DateTime End);
