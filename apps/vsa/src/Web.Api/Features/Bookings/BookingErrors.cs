using Web.Api.Common;

namespace Web.Api.Features.Bookings;

public static class BookingErrors
{
    public static Error NotFound(Guid bookingId) => Error.NotFound(
        "Bookings.NotFound",
        $"The booking with the Id = '{bookingId}' was not found.");

    public static Error RoomInactive(Guid roomId) => Error.Problem(
        "Bookings.RoomInactive",
        $"The room with the Id = '{roomId}' is not accepting bookings.");

    public static readonly Error StartInPast = Error.Problem(
        "Bookings.StartInPast",
        "The booking must start in the future.");

    public static Error CapacityExceeded(int capacity) => Error.Problem(
        "Bookings.CapacityExceeded",
        $"The room fits at most {capacity} attendees.");

    public static readonly Error Overlap = Error.Conflict(
        "Bookings.Overlap",
        "The room is already booked for part of this time.");

    public static Error AlreadyCancelled(Guid bookingId) => Error.Conflict(
        "Bookings.AlreadyCancelled",
        $"The booking with the Id = '{bookingId}' is already cancelled.");

    public static Error AlreadyStarted(Guid bookingId) => Error.Problem(
        "Bookings.AlreadyStarted",
        $"The booking with the Id = '{bookingId}' has already started.");
}
