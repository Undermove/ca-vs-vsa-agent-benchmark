using Web.Api.Common;

namespace Web.Api.Features.Rooms;

public static class RoomErrors
{
    public static Error NotFound(Guid roomId) => Error.NotFound(
        "Rooms.NotFound",
        $"The room with the Id = '{roomId}' was not found.");

    public static readonly Error NameNotUnique = Error.Conflict(
        "Rooms.NameNotUnique",
        "Another room already uses this name.");

    public static Error AlreadyInactive(Guid roomId) => Error.Conflict(
        "Rooms.AlreadyInactive",
        $"The room with the Id = '{roomId}' is already inactive.");

    public static Error HasUpcomingBookings(Guid roomId) => Error.Conflict(
        "Rooms.HasUpcomingBookings",
        $"The room with the Id = '{roomId}' still has upcoming bookings.");
}
