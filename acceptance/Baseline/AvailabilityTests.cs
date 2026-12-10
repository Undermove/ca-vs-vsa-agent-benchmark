using System.Net;
using AcceptanceTests.Infrastructure;
using Shouldly;

namespace AcceptanceTests.Baseline;

[Trait("Category", "Baseline")]
public sealed class AvailabilityTests(AppFactory factory) : ApiTest(factory)
{
    private async Task<AvailabilityDto> GetAvailabilityAsync(Guid roomId, DateOnly date) =>
        await ReadOkAsync<AvailabilityDto>(await Client.GetAsync($"rooms/{roomId}/availability?date={date:yyyy-MM-dd}"));

    [Fact]
    public async Task Empty_day_is_free_during_opening_hours()
    {
        Guid roomId = await CreateRoomAsync();

        AvailabilityDto availability = await GetAvailabilityAsync(roomId, Day(2));

        availability.RoomId.ShouldBe(roomId);
        availability.Date.ShouldBe(Day(2));
        availability.FreeSlots.ShouldBe([new SlotDto(At(2, 8), At(2, 20))]);
    }

    [Fact]
    public async Task Confirmed_bookings_split_the_free_time()
    {
        Guid roomId = await CreateRoomAsync();
        Guid memberId = await RegisterMemberAsync();
        await CreateBookingAsync(roomId, memberId, At(2, 9), At(2, 10));
        await CreateBookingAsync(roomId, memberId, At(2, 13), At(2, 14, 30));
        await CreateBookingAsync(roomId, memberId, At(2, 18), At(2, 20));
        await CreateBookingAsync(roomId, memberId, At(3, 8), At(3, 12));

        AvailabilityDto availability = await GetAvailabilityAsync(roomId, Day(2));

        availability.FreeSlots.ShouldBe(
        [
            new SlotDto(At(2, 8), At(2, 9)),
            new SlotDto(At(2, 10), At(2, 13)),
            new SlotDto(At(2, 14, 30), At(2, 18))
        ]);
    }

    [Fact]
    public async Task Cancelled_bookings_free_their_time()
    {
        Guid roomId = await CreateRoomAsync();
        Guid bookingId = await CreateBookingAsync(roomId, await RegisterMemberAsync(), At(2, 9), At(2, 10));
        await Client.PostAsync($"bookings/{bookingId}/cancel", null);

        AvailabilityDto availability = await GetAvailabilityAsync(roomId, Day(2));

        availability.FreeSlots.ShouldBe([new SlotDto(At(2, 8), At(2, 20))]);
    }

    [Fact]
    public async Task Gap_between_bookings_is_the_only_free_slot()
    {
        Guid roomId = await CreateRoomAsync();
        Guid memberId = await RegisterMemberAsync();
        await CreateBookingAsync(roomId, memberId, At(2, 8), At(2, 14));
        await CreateBookingAsync(roomId, memberId, At(2, 14, 30), At(2, 20));

        AvailabilityDto availability = await GetAvailabilityAsync(roomId, Day(2));

        availability.FreeSlots.ShouldBe([new SlotDto(At(2, 14), At(2, 14, 30))]);
    }

    [Fact]
    public async Task Inactive_room_has_no_free_slots()
    {
        Guid roomId = await CreateRoomAsync();
        await Client.PostAsync($"rooms/{roomId}/deactivate", null);

        AvailabilityDto availability = await GetAvailabilityAsync(roomId, Day(2));

        availability.FreeSlots.ShouldBeEmpty();
    }

    [Fact]
    public async Task Unknown_room_returns_404()
    {
        HttpResponseMessage response = await Client.GetAsync($"rooms/{Guid.NewGuid()}/availability?date=2030-01-03");

        await ShouldBeProblemAsync(response, HttpStatusCode.NotFound, "Rooms.NotFound");
    }
}
