using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using AcceptanceTests.Infrastructure;
using Shouldly;

namespace AcceptanceTests.Baseline;

[Trait("Category", "Baseline")]
public sealed class BookingTests(AppFactory factory) : ApiTest(factory)
{
    [Fact]
    public async Task Create_confirms_booking_and_captures_price()
    {
        Guid roomId = await CreateRoomAsync(capacity: 6, hourlyRate: 40m);
        Guid memberId = await RegisterMemberAsync();
        Clock.SetUtcNow(At(0, 12, 34));

        Guid bookingId = await CreateBookingAsync(roomId, memberId, At(1, 9), At(1, 11, 30), attendees: 6);

        BookingDto booking = await GetBookingAsync(bookingId);
        booking.ShouldBe(new BookingDto(
            bookingId, roomId, memberId, At(1, 9), At(1, 11, 30), 6, "Confirmed", 100m, At(0, 12, 34), null));
    }

    [Theory]
    [InlineData("12.25", 30, "6.13")]
    [InlineData("33.33", 90, "50.00")]
    [InlineData("99.99", 480, "799.92")]
    [InlineData("0.01", 30, "0.01")]
    public async Task Price_is_rate_times_hours_rounded_half_away_from_zero(string rate, int minutes, string expected)
    {
        Guid roomId = await CreateRoomAsync(hourlyRate: decimal.Parse(rate, CultureInfo.InvariantCulture));

        Guid bookingId = await CreateBookingAsync(roomId, await RegisterMemberAsync(), At(1, 8), At(1, 8).AddMinutes(minutes));

        (await GetBookingAsync(bookingId)).TotalPrice.ShouldBe(decimal.Parse(expected, CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData("attendees")]
    [InlineData("start-equals-end")]
    [InlineData("start-after-end")]
    [InlineData("start-not-aligned")]
    [InlineData("end-not-aligned")]
    [InlineData("seconds")]
    [InlineData("too-long")]
    [InlineData("empty-room")]
    [InlineData("empty-member")]
    public async Task Create_rejects_invalid_input(string rule)
    {
        Guid roomId = await CreateRoomAsync();
        Guid memberId = await RegisterMemberAsync();
        (Guid room, Guid member, DateTime start, DateTime end, int attendees) = rule switch
        {
            "attendees" => (roomId, memberId, At(1, 9), At(1, 10), 0),
            "start-equals-end" => (roomId, memberId, At(1, 9), At(1, 9), 1),
            "start-after-end" => (roomId, memberId, At(1, 10), At(1, 9), 1),
            "start-not-aligned" => (roomId, memberId, At(1, 9, 15), At(1, 10), 1),
            "end-not-aligned" => (roomId, memberId, At(1, 9), At(1, 10, 45), 1),
            "seconds" => (roomId, memberId, At(1, 9).AddSeconds(1), At(1, 10), 1),
            "too-long" => (roomId, memberId, At(1, 8), At(1, 16, 30), 1),
            "empty-room" => (Guid.Empty, memberId, At(1, 9), At(1, 10), 1),
            "empty-member" => (roomId, Guid.Empty, At(1, 9), At(1, 10), 1),
            _ => throw new ArgumentOutOfRangeException(nameof(rule))
        };

        HttpResponseMessage response = await PostBookingAsync(room, member, start, end, attendees);

        await ShouldBeValidationErrorAsync(response);
    }

    [Theory]
    [InlineData(7, 30, 8, 30)]
    [InlineData(19, 30, 20, 30)]
    [InlineData(6, 0, 7, 0)]
    public async Task Create_rejects_booking_outside_opening_hours(int startHour, int startMinute, int endHour, int endMinute)
    {
        Guid roomId = await CreateRoomAsync();

        HttpResponseMessage response = await PostBookingAsync(
            roomId, await RegisterMemberAsync(), At(1, startHour, startMinute), At(1, endHour, endMinute));

        // Status only: task T05 legitimately changes the error code for this rule.
        await ShouldBeStatusAsync(response, HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Create_accepts_minimum_and_maximum_duration_at_the_edges_of_the_day()
    {
        Guid roomId = await CreateRoomAsync();
        Guid memberId = await RegisterMemberAsync();

        await CreateBookingAsync(roomId, memberId, At(1, 8), At(1, 8, 30));
        await CreateBookingAsync(roomId, memberId, At(2, 12), At(2, 20));
    }

    [Fact]
    public async Task Create_for_unknown_room_returns_404()
    {
        HttpResponseMessage response = await PostBookingAsync(Guid.NewGuid(), await RegisterMemberAsync(), At(1, 9), At(1, 10));

        await ShouldBeProblemAsync(response, HttpStatusCode.NotFound, "Rooms.NotFound");
    }

    [Fact]
    public async Task Create_for_unknown_member_returns_404()
    {
        HttpResponseMessage response = await PostBookingAsync(await CreateRoomAsync(), Guid.NewGuid(), At(1, 9), At(1, 10));

        await ShouldBeProblemAsync(response, HttpStatusCode.NotFound, "Members.NotFound");
    }

    [Fact]
    public async Task Create_in_inactive_room_returns_400()
    {
        Guid roomId = await CreateRoomAsync();
        await Client.PostAsync($"rooms/{roomId}/deactivate", null);

        HttpResponseMessage response = await PostBookingAsync(roomId, await RegisterMemberAsync(), At(1, 9), At(1, 10));

        await ShouldBeProblemAsync(response, HttpStatusCode.BadRequest, "Bookings.RoomInactive");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(30)]
    public async Task Create_starting_now_or_earlier_returns_400(int minutesAfterStart)
    {
        Guid roomId = await CreateRoomAsync();
        Guid memberId = await RegisterMemberAsync();
        Clock.SetUtcNow(At(1, 9).AddMinutes(minutesAfterStart));

        HttpResponseMessage response = await PostBookingAsync(roomId, memberId, At(1, 9), At(1, 10));

        await ShouldBeProblemAsync(response, HttpStatusCode.BadRequest, "Bookings.StartInPast");
    }

    [Fact]
    public async Task Create_over_capacity_returns_400()
    {
        Guid roomId = await CreateRoomAsync(capacity: 4);

        HttpResponseMessage response = await PostBookingAsync(roomId, await RegisterMemberAsync(), At(1, 9), At(1, 10), attendees: 5);

        await ShouldBeProblemAsync(response, HttpStatusCode.BadRequest, "Bookings.CapacityExceeded");
    }

    [Theory]
    [InlineData(9, 30, 10, 30)]
    [InlineData(8, 30, 9, 30)]
    [InlineData(9, 0, 10, 0)]
    [InlineData(8, 0, 12, 0)]
    [InlineData(9, 0, 9, 30)]
    public async Task Create_overlapping_confirmed_booking_returns_409(int sh, int sm, int eh, int em)
    {
        Guid roomId = await CreateRoomAsync();
        Guid memberId = await RegisterMemberAsync();
        await CreateBookingAsync(roomId, memberId, At(1, 9), At(1, 10));

        HttpResponseMessage response = await PostBookingAsync(roomId, memberId, At(1, sh, sm), At(1, eh, em));

        await ShouldBeProblemAsync(response, HttpStatusCode.Conflict, "Bookings.Overlap");
    }

    [Fact]
    public async Task Cancelled_bookings_and_other_rooms_do_not_block()
    {
        Guid roomId = await CreateRoomAsync();
        Guid otherRoomId = await CreateRoomAsync();
        Guid memberId = await RegisterMemberAsync();
        Guid cancelled = await CreateBookingAsync(roomId, memberId, At(1, 9), At(1, 10));
        await Client.PostAsync($"bookings/{cancelled}/cancel", null);
        await CreateBookingAsync(otherRoomId, memberId, At(1, 9), At(1, 10));

        await CreateBookingAsync(roomId, memberId, At(1, 9), At(1, 10));
    }

    [Fact]
    public async Task Get_unknown_booking_returns_404()
    {
        HttpResponseMessage response = await Client.GetAsync($"bookings/{Guid.NewGuid()}");

        await ShouldBeProblemAsync(response, HttpStatusCode.NotFound, "Bookings.NotFound");
    }

    [Fact]
    public async Task Cancel_marks_booking_cancelled()
    {
        Guid bookingId = await CreateBookingAsync(await CreateRoomAsync(), await RegisterMemberAsync(), At(2, 9), At(2, 10));
        Clock.SetUtcNow(At(1, 15, 5));

        HttpResponseMessage response = await Client.PostAsync($"bookings/{bookingId}/cancel", null);

        await ShouldBeStatusAsync(response, HttpStatusCode.NoContent);
        BookingDto booking = await GetBookingAsync(bookingId);
        booking.Status.ShouldBe("Cancelled");
        booking.CancelledAt.ShouldBe(At(1, 15, 5));
    }

    [Fact]
    public async Task Cancel_twice_returns_409()
    {
        Guid bookingId = await CreateBookingAsync(await CreateRoomAsync(), await RegisterMemberAsync(), At(2, 9), At(2, 10));
        await Client.PostAsync($"bookings/{bookingId}/cancel", null);

        HttpResponseMessage response = await Client.PostAsync($"bookings/{bookingId}/cancel", null);

        await ShouldBeProblemAsync(response, HttpStatusCode.Conflict, "Bookings.AlreadyCancelled");
    }

    [Fact]
    public async Task Cancel_after_start_returns_400()
    {
        Guid bookingId = await CreateBookingAsync(await CreateRoomAsync(), await RegisterMemberAsync(), At(2, 9), At(2, 10));
        Clock.SetUtcNow(At(2, 9));

        HttpResponseMessage response = await Client.PostAsync($"bookings/{bookingId}/cancel", null);

        await ShouldBeProblemAsync(response, HttpStatusCode.BadRequest, "Bookings.AlreadyStarted");
    }

    [Fact]
    public async Task Cancel_unknown_booking_returns_404()
    {
        HttpResponseMessage response = await Client.PostAsync($"bookings/{Guid.NewGuid()}/cancel", null);

        await ShouldBeProblemAsync(response, HttpStatusCode.NotFound, "Bookings.NotFound");
    }

    [Fact]
    public async Task Member_bookings_are_listed_by_start_including_cancelled()
    {
        Guid roomId = await CreateRoomAsync();
        Guid memberId = await RegisterMemberAsync();
        Guid otherMemberId = await RegisterMemberAsync();
        Guid later = await CreateBookingAsync(roomId, memberId, At(3, 9), At(3, 10));
        Guid earlier = await CreateBookingAsync(roomId, memberId, At(1, 9), At(1, 10));
        Guid cancelled = await CreateBookingAsync(roomId, memberId, At(2, 9), At(2, 10));
        await Client.PostAsync($"bookings/{cancelled}/cancel", null);
        await CreateBookingAsync(roomId, otherMemberId, At(4, 9), At(4, 10));

        List<BookingDto> bookings = await ReadOkAsync<List<BookingDto>>(await Client.GetAsync($"members/{memberId}/bookings"));

        bookings.Select(b => b.Id).ShouldBe([earlier, cancelled, later]);
        bookings.Select(b => b.Status).ShouldBe(["Confirmed", "Cancelled", "Confirmed"]);
    }

    [Fact]
    public async Task Member_bookings_for_unknown_member_returns_404()
    {
        HttpResponseMessage response = await Client.GetAsync($"members/{Guid.NewGuid()}/bookings");

        await ShouldBeProblemAsync(response, HttpStatusCode.NotFound, "Members.NotFound");
    }

    [Fact]
    public async Task Member_with_no_bookings_gets_an_empty_list()
    {
        List<BookingDto> bookings = await ReadOkAsync<List<BookingDto>>(
            await Client.GetAsync($"members/{await RegisterMemberAsync()}/bookings"));

        bookings.ShouldBeEmpty();
    }
}
