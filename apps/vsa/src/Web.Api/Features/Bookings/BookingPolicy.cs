namespace Web.Api.Features.Bookings;

public static class BookingPolicy
{
    public static readonly TimeOnly OpensAt = new(8, 0);

    public static readonly TimeOnly ClosesAt = new(20, 0);

    public static readonly TimeSpan SlotLength = TimeSpan.FromMinutes(30);

    public static readonly TimeSpan MinDuration = TimeSpan.FromMinutes(30);

    public static readonly TimeSpan MaxDuration = TimeSpan.FromHours(8);

    public static bool IsAlignedToSlot(DateTime value) =>
        value.Minute % SlotLength.Minutes == 0 &&
        value.Second == 0 &&
        value.Millisecond == 0 &&
        value.Microsecond == 0;

    public static bool IsWithinOpeningHours(DateTime start, DateTime end) =>
        start.Date == end.Date &&
        TimeOnly.FromDateTime(start) >= OpensAt &&
        TimeOnly.FromDateTime(end) <= ClosesAt;

    public static decimal CalculatePrice(decimal hourlyRate, DateTime start, DateTime end) =>
        decimal.Round(
            hourlyRate * (decimal)(end - start).TotalHours,
            2,
            MidpointRounding.AwayFromZero);
}
