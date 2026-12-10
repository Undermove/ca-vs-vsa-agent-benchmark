using System.Net;
using System.Net.Http.Json;
using AcceptanceTests.Infrastructure;
using Shouldly;

namespace AcceptanceTests.Baseline;

[Trait("Category", "Baseline")]
public sealed class RoomTests(AppFactory factory) : ApiTest(factory)
{
    [Fact]
    public async Task Create_returns_id_of_an_active_room()
    {
        string name = Unique("Atlas");

        Guid roomId = await CreateRoomAsync(capacity: 8, hourlyRate: 42.5m, name: name);

        RoomDto room = await GetRoomAsync(roomId);
        room.ShouldBe(new RoomDto(roomId, name, 8, 42.5m, true));
    }

    [Theory]
    [InlineData("", 5, 10)]
    [InlineData(null, 5, 10)]
    [InlineData("TOO_LONG", 5, 10)]
    [InlineData("ok", 0, 10)]
    [InlineData("ok", 51, 10)]
    [InlineData("ok", 5, 0)]
    [InlineData("ok", 5, -1)]
    [InlineData("ok", 5, 1000.01)]
    public async Task Create_rejects_invalid_input(string? name, int capacity, double hourlyRate)
    {
        name = name switch
        {
            "TOO_LONG" => new string('x', 101),
            "ok" => Unique("Room"),
            _ => name
        };

        HttpResponseMessage response = await Client.PostAsJsonAsync(
            "rooms",
            new { name, capacity, hourlyRate = (decimal)hourlyRate });

        await ShouldBeValidationErrorAsync(response);
    }

    [Fact]
    public async Task Create_accepts_boundary_values()
    {
        await CreateRoomAsync(capacity: 1, hourlyRate: 0.01m, name: Unique("Min"));
        await CreateRoomAsync(capacity: 50, hourlyRate: 1000m, name: new string('m', 68) + Guid.NewGuid().ToString("N"));
    }

    [Fact]
    public async Task Create_rejects_duplicate_name_ignoring_case()
    {
        string name = Unique("Boardroom");
        await CreateRoomAsync(name: name);

        HttpResponseMessage response = await Client.PostAsJsonAsync(
            "rooms",
            new { name = name.ToUpperInvariant(), capacity = 4, hourlyRate = 10m });

        await ShouldBeProblemAsync(response, HttpStatusCode.Conflict, "Rooms.NameNotUnique");
    }

    [Fact]
    public async Task Get_unknown_room_returns_404()
    {
        HttpResponseMessage response = await Client.GetAsync($"rooms/{Guid.NewGuid()}");

        await ShouldBeProblemAsync(response, HttpStatusCode.NotFound, "Rooms.NotFound");
    }

    [Fact]
    public async Task List_returns_active_rooms_ordered_by_name_filtered_by_capacity()
    {
        string prefix = $"List-{Guid.NewGuid():N}";
        Guid small = await CreateRoomAsync(capacity: 2, name: $"{prefix}-c");
        Guid big = await CreateRoomAsync(capacity: 20, name: $"{prefix}-b");
        Guid medium = await CreateRoomAsync(capacity: 6, name: $"{prefix}-a");
        Guid inactive = await CreateRoomAsync(capacity: 30, name: $"{prefix}-d");
        (await Client.PostAsync($"rooms/{inactive}/deactivate", null)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        List<RoomDto> all = await ReadOkAsync<List<RoomDto>>(await Client.GetAsync("rooms"));
        List<RoomDto> filtered = await ReadOkAsync<List<RoomDto>>(await Client.GetAsync("rooms?minCapacity=6"));

        all.ShouldAllBe(r => r.IsActive);
        all.Where(r => r.Name.StartsWith(prefix, StringComparison.Ordinal)).Select(r => r.Id)
            .ShouldBe([medium, big, small]);
        filtered.ShouldAllBe(r => r.Capacity >= 6);
        filtered.Where(r => r.Name.StartsWith(prefix, StringComparison.Ordinal)).Select(r => r.Id)
            .ShouldBe([medium, big]);
    }

    [Fact]
    public async Task Update_changes_name_capacity_and_rate()
    {
        Guid roomId = await CreateRoomAsync();
        string newName = Unique("Renamed");

        HttpResponseMessage response = await Client.PutAsJsonAsync(
            $"rooms/{roomId}",
            new { name = newName, capacity = 12, hourlyRate = 75.25m });

        await ShouldBeStatusAsync(response, HttpStatusCode.NoContent);
        (await GetRoomAsync(roomId)).ShouldBe(new RoomDto(roomId, newName, 12, 75.25m, true));
    }

    [Fact]
    public async Task Update_allows_keeping_its_own_name_with_different_case()
    {
        string name = Unique("Keep");
        Guid roomId = await CreateRoomAsync(name: name);

        HttpResponseMessage response = await Client.PutAsJsonAsync(
            $"rooms/{roomId}",
            new { name = name.ToUpperInvariant(), capacity = 3, hourlyRate = 20m });

        await ShouldBeStatusAsync(response, HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Update_rejects_name_of_another_room()
    {
        string taken = Unique("Taken");
        await CreateRoomAsync(name: taken);
        Guid roomId = await CreateRoomAsync();

        HttpResponseMessage response = await Client.PutAsJsonAsync(
            $"rooms/{roomId}",
            new { name = taken, capacity = 3, hourlyRate = 20m });

        await ShouldBeProblemAsync(response, HttpStatusCode.Conflict, "Rooms.NameNotUnique");
    }

    [Fact]
    public async Task Update_validates_input()
    {
        Guid roomId = await CreateRoomAsync();

        HttpResponseMessage response = await Client.PutAsJsonAsync(
            $"rooms/{roomId}",
            new { name = "x", capacity = 0, hourlyRate = 20m });

        await ShouldBeValidationErrorAsync(response);
    }

    [Fact]
    public async Task Update_unknown_room_returns_404()
    {
        HttpResponseMessage response = await Client.PutAsJsonAsync(
            $"rooms/{Guid.NewGuid()}",
            new { name = Unique("Ghost"), capacity = 3, hourlyRate = 20m });

        await ShouldBeProblemAsync(response, HttpStatusCode.NotFound, "Rooms.NotFound");
    }

    [Fact]
    public async Task Update_rate_does_not_reprice_existing_bookings()
    {
        Guid roomId = await CreateRoomAsync(hourlyRate: 40m);
        Guid memberId = await RegisterMemberAsync();
        Guid bookingId = await CreateBookingAsync(roomId, memberId, At(1, 9), At(1, 11));

        await Client.PutAsJsonAsync($"rooms/{roomId}", new { name = Unique("Repriced"), capacity = 10, hourlyRate = 99m });

        (await GetBookingAsync(bookingId)).TotalPrice.ShouldBe(80m);
    }

    [Fact]
    public async Task Deactivate_marks_room_inactive()
    {
        Guid roomId = await CreateRoomAsync();

        HttpResponseMessage response = await Client.PostAsync($"rooms/{roomId}/deactivate", null);

        await ShouldBeStatusAsync(response, HttpStatusCode.NoContent);
        (await GetRoomAsync(roomId)).IsActive.ShouldBeFalse();
    }

    [Fact]
    public async Task Deactivate_twice_returns_409()
    {
        Guid roomId = await CreateRoomAsync();
        await Client.PostAsync($"rooms/{roomId}/deactivate", null);

        HttpResponseMessage response = await Client.PostAsync($"rooms/{roomId}/deactivate", null);

        await ShouldBeProblemAsync(response, HttpStatusCode.Conflict, "Rooms.AlreadyInactive");
    }

    [Fact]
    public async Task Deactivate_unknown_room_returns_404()
    {
        HttpResponseMessage response = await Client.PostAsync($"rooms/{Guid.NewGuid()}/deactivate", null);

        await ShouldBeProblemAsync(response, HttpStatusCode.NotFound, "Rooms.NotFound");
    }

    [Fact]
    public async Task Deactivate_with_upcoming_booking_returns_409()
    {
        Guid roomId = await CreateRoomAsync();
        await CreateBookingAsync(roomId, await RegisterMemberAsync(), At(3, 9), At(3, 10));

        HttpResponseMessage response = await Client.PostAsync($"rooms/{roomId}/deactivate", null);

        await ShouldBeProblemAsync(response, HttpStatusCode.Conflict, "Rooms.HasUpcomingBookings");
    }

    [Fact]
    public async Task Deactivate_with_in_progress_booking_returns_409()
    {
        Guid roomId = await CreateRoomAsync();
        await CreateBookingAsync(roomId, await RegisterMemberAsync(), At(3, 9), At(3, 11));
        Clock.SetUtcNow(At(3, 10));

        HttpResponseMessage response = await Client.PostAsync($"rooms/{roomId}/deactivate", null);

        await ShouldBeProblemAsync(response, HttpStatusCode.Conflict, "Rooms.HasUpcomingBookings");
    }

    [Fact]
    public async Task Deactivate_ignores_finished_and_cancelled_bookings()
    {
        Guid roomId = await CreateRoomAsync();
        Guid memberId = await RegisterMemberAsync();
        await CreateBookingAsync(roomId, memberId, At(1, 9), At(1, 10));
        Guid cancelled = await CreateBookingAsync(roomId, memberId, At(5, 9), At(5, 10));
        await Client.PostAsync($"bookings/{cancelled}/cancel", null);
        Clock.SetUtcNow(At(1, 10));

        HttpResponseMessage response = await Client.PostAsync($"rooms/{roomId}/deactivate", null);

        await ShouldBeStatusAsync(response, HttpStatusCode.NoContent);
    }
}
