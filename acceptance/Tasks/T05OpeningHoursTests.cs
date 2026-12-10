using System.Net;
using System.Net.Http.Json;
using AcceptanceTests.Infrastructure;
using Shouldly;

namespace AcceptanceTests.Tasks;

[Trait("Category", "T05")]
public sealed class T05OpeningHoursTests(AppFactory factory) : ApiTest(factory)
{
    private sealed record RoomWithHoursDto(Guid Id, string Name, int Capacity, decimal HourlyRate, bool IsActive, string OpensAt, string ClosesAt);

    private async Task<Guid> CreateRoomWithHoursAsync(string opensAt, string closesAt) =>
        await ReadIdAsync(await Client.PostAsJsonAsync(
            "rooms",
            new { name = Unique("Hours"), capacity = 10, hourlyRate = 50m, opensAt, closesAt }));

    private async Task<RoomWithHoursDto> GetRoomWithHoursAsync(Guid roomId) =>
        await ReadOkAsync<RoomWithHoursDto>(await Client.GetAsync($"rooms/{roomId}"));

    // "HH:mm" is the contract; "HH:mm:ss" is tolerated so the test checks behavior, not formatting.
    private static void ShouldBeTime(string actual, string expected) =>
        TimeOnly.Parse(actual, System.Globalization.CultureInfo.InvariantCulture)
            .ShouldBe(TimeOnly.Parse(expected, System.Globalization.CultureInfo.InvariantCulture));

    [Fact]
    public async Task Rooms_default_to_08_00_to_20_00()
    {
        Guid roomId = await CreateRoomAsync();

        RoomWithHoursDto room = await GetRoomWithHoursAsync(roomId);

        ShouldBeTime(room.OpensAt, "08:00");
        ShouldBeTime(room.ClosesAt, "20:00");
    }

    [Fact]
    public async Task Rooms_can_have_their_own_hours_and_list_returns_them()
    {
        Guid roomId = await CreateRoomWithHoursAsync("09:30", "17:00");

        RoomWithHoursDto room = await GetRoomWithHoursAsync(roomId);
        List<RoomWithHoursDto> rooms = await ReadOkAsync<List<RoomWithHoursDto>>(await Client.GetAsync("rooms"));

        ShouldBeTime(room.OpensAt, "09:30");
        ShouldBeTime(room.ClosesAt, "17:00");
        RoomWithHoursDto listed = rooms.Single(r => r.Id == roomId);
        ShouldBeTime(listed.OpensAt, "09:30");
        ShouldBeTime(listed.ClosesAt, "17:00");
    }

    [Fact]
    public async Task Update_without_hours_keeps_them_and_update_with_hours_changes_them()
    {
        Guid roomId = await CreateRoomWithHoursAsync("10:00", "16:00");

        await ShouldBeStatusAsync(
            await Client.PutAsJsonAsync($"rooms/{roomId}", new { name = Unique("Kept"), capacity = 4, hourlyRate = 20m }),
            HttpStatusCode.NoContent);
        RoomWithHoursDto kept = await GetRoomWithHoursAsync(roomId);
        ShouldBeTime(kept.OpensAt, "10:00");
        ShouldBeTime(kept.ClosesAt, "16:00");

        await ShouldBeStatusAsync(
            await Client.PutAsJsonAsync(
                $"rooms/{roomId}",
                new { name = Unique("Changed"), capacity = 4, hourlyRate = 20m, opensAt = "07:00", closesAt = "22:30" }),
            HttpStatusCode.NoContent);
        RoomWithHoursDto changed = await GetRoomWithHoursAsync(roomId);
        ShouldBeTime(changed.OpensAt, "07:00");
        ShouldBeTime(changed.ClosesAt, "22:30");
    }

    [Theory]
    [InlineData("09:15", "17:00")]
    [InlineData("09:00", "17:45")]
    [InlineData("17:00", "09:00")]
    [InlineData("09:00", "09:00")]
    public async Task Invalid_hours_are_rejected_on_create(string opensAt, string closesAt)
    {
        HttpResponseMessage response = await Client.PostAsJsonAsync(
            "rooms",
            new { name = Unique("Bad"), capacity = 10, hourlyRate = 50m, opensAt, closesAt });

        await ShouldBeValidationErrorAsync(response);
    }

    [Fact]
    public async Task Invalid_hours_are_rejected_on_update()
    {
        Guid roomId = await CreateRoomAsync();

        HttpResponseMessage response = await Client.PutAsJsonAsync(
            $"rooms/{roomId}",
            new { name = Unique("Bad"), capacity = 4, hourlyRate = 20m, opensAt = "18:00", closesAt = "08:00" });

        await ShouldBeValidationErrorAsync(response);
    }

    [Fact]
    public async Task Booking_inside_room_hours_but_outside_the_old_window_is_accepted()
    {
        Guid roomId = await CreateRoomWithHoursAsync("06:00", "23:00");
        Guid memberId = await RegisterMemberAsync();

        await CreateBookingAsync(roomId, memberId, At(2, 6), At(2, 7, 30));
        await CreateBookingAsync(roomId, memberId, At(2, 21), At(2, 23));
    }

    [Theory]
    [InlineData(8, 0, 9, 0)]
    [InlineData(8, 30, 10, 0)]
    [InlineData(16, 30, 17, 30)]
    public async Task Booking_outside_room_hours_returns_400(int sh, int sm, int eh, int em)
    {
        Guid roomId = await CreateRoomWithHoursAsync("09:00", "17:00");

        HttpResponseMessage response = await PostBookingAsync(roomId, await RegisterMemberAsync(), At(2, sh, sm), At(2, eh, em));

        await ShouldBeProblemAsync(response, HttpStatusCode.BadRequest, "Bookings.OutsideOpeningHours");
    }

    [Fact]
    public async Task Booking_outside_default_hours_returns_the_new_error_code()
    {
        Guid roomId = await CreateRoomAsync();

        HttpResponseMessage response = await PostBookingAsync(roomId, await RegisterMemberAsync(), At(2, 7, 30), At(2, 8, 30));

        await ShouldBeProblemAsync(response, HttpStatusCode.BadRequest, "Bookings.OutsideOpeningHours");
    }

    [Fact]
    public async Task Availability_uses_room_hours()
    {
        Guid roomId = await CreateRoomWithHoursAsync("09:00", "17:00");
        await CreateBookingAsync(roomId, await RegisterMemberAsync(), At(2, 12), At(2, 13));

        AvailabilityDto availability = await ReadOkAsync<AvailabilityDto>(
            await Client.GetAsync($"rooms/{roomId}/availability?date={Day(2):yyyy-MM-dd}"));

        availability.FreeSlots.ShouldBe(
        [
            new SlotDto(At(2, 9), At(2, 12)),
            new SlotDto(At(2, 13), At(2, 17))
        ]);
    }
}
