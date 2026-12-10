using System.Net;
using System.Net.Http.Json;
using AcceptanceTests.Infrastructure;
using Shouldly;

namespace AcceptanceTests.Tasks;

[Trait("Category", "T01")]
public sealed class T01RescheduleTests(AppFactory factory) : ApiTest(factory)
{
    private Task<HttpResponseMessage> RescheduleAsync(Guid bookingId, DateTime start, DateTime end) =>
        Client.PostAsJsonAsync($"bookings/{bookingId}/reschedule", new { start, end });

    [Fact]
    public async Task Reschedule_moves_booking_and_reprices_with_current_rate()
    {
        Guid roomId = await CreateRoomAsync(capacity: 5, hourlyRate: 40m);
        Guid memberId = await RegisterMemberAsync();
        Guid bookingId = await CreateBookingAsync(roomId, memberId, At(2, 9), At(2, 10), attendees: 3);
        await Client.PutAsJsonAsync($"rooms/{roomId}", new { name = Unique("Repriced"), capacity = 5, hourlyRate = 60m });

        HttpResponseMessage response = await RescheduleAsync(bookingId, At(3, 14), At(3, 16, 30));

        await ShouldBeStatusAsync(response, HttpStatusCode.NoContent);
        BookingDto booking = await GetBookingAsync(bookingId);
        booking.Id.ShouldBe(bookingId);
        booking.RoomId.ShouldBe(roomId);
        booking.MemberId.ShouldBe(memberId);
        booking.Attendees.ShouldBe(3);
        booking.Start.ShouldBe(At(3, 14));
        booking.End.ShouldBe(At(3, 16, 30));
        booking.Status.ShouldBe("Confirmed");
        booking.TotalPrice.ShouldBe(150m);
    }

    [Fact]
    public async Task Reschedule_can_overlap_its_own_old_time()
    {
        Guid roomId = await CreateRoomAsync();
        Guid bookingId = await CreateBookingAsync(roomId, await RegisterMemberAsync(), At(2, 9), At(2, 10));

        HttpResponseMessage response = await RescheduleAsync(bookingId, At(2, 9, 30), At(2, 10, 30));

        await ShouldBeStatusAsync(response, HttpStatusCode.NoContent);
        (await GetBookingAsync(bookingId)).Start.ShouldBe(At(2, 9, 30));
    }

    [Fact]
    public async Task Reschedule_into_another_booking_returns_409()
    {
        Guid roomId = await CreateRoomAsync();
        Guid memberId = await RegisterMemberAsync();
        await CreateBookingAsync(roomId, memberId, At(2, 12), At(2, 13));
        Guid bookingId = await CreateBookingAsync(roomId, memberId, At(2, 9), At(2, 10));

        HttpResponseMessage response = await RescheduleAsync(bookingId, At(2, 11, 30), At(2, 12, 30));

        await ShouldBeProblemAsync(response, HttpStatusCode.Conflict, "Bookings.Overlap");
        (await GetBookingAsync(bookingId)).Start.ShouldBe(At(2, 9));
    }

    [Fact]
    public async Task Reschedule_ignores_cancelled_bookings_and_other_rooms()
    {
        Guid roomId = await CreateRoomAsync();
        Guid otherRoomId = await CreateRoomAsync();
        Guid memberId = await RegisterMemberAsync();
        Guid cancelled = await CreateBookingAsync(roomId, memberId, At(2, 12), At(2, 13));
        await Client.PostAsync($"bookings/{cancelled}/cancel", null);
        await CreateBookingAsync(otherRoomId, memberId, At(2, 12), At(2, 13));
        Guid bookingId = await CreateBookingAsync(roomId, memberId, At(2, 9), At(2, 10));

        HttpResponseMessage response = await RescheduleAsync(bookingId, At(2, 12), At(2, 13));

        await ShouldBeStatusAsync(response, HttpStatusCode.NoContent);
    }

    [Theory]
    [InlineData("start-after-end")]
    [InlineData("not-aligned")]
    [InlineData("too-long")]
    [InlineData("too-short")]
    [InlineData("before-opening")]
    [InlineData("after-closing")]
    public async Task Reschedule_validates_the_new_time(string rule)
    {
        Guid bookingId = await CreateBookingAsync(await CreateRoomAsync(), await RegisterMemberAsync(), At(2, 9), At(2, 10));
        (DateTime start, DateTime end) = rule switch
        {
            "start-after-end" => (At(3, 11), At(3, 10)),
            "not-aligned" => (At(3, 9, 10), At(3, 10)),
            "too-long" => (At(3, 8), At(3, 16, 30)),
            "too-short" => (At(3, 9), At(3, 9)),
            "before-opening" => (At(3, 7), At(3, 9)),
            "after-closing" => (At(3, 19), At(3, 21)),
            _ => throw new ArgumentOutOfRangeException(nameof(rule))
        };

        HttpResponseMessage response = await RescheduleAsync(bookingId, start, end);

        await ShouldBeValidationErrorAsync(response);
    }

    [Fact]
    public async Task Reschedule_unknown_booking_returns_404()
    {
        HttpResponseMessage response = await RescheduleAsync(Guid.NewGuid(), At(3, 9), At(3, 10));

        await ShouldBeProblemAsync(response, HttpStatusCode.NotFound, "Bookings.NotFound");
    }

    [Fact]
    public async Task Reschedule_cancelled_booking_returns_409()
    {
        Guid bookingId = await CreateBookingAsync(await CreateRoomAsync(), await RegisterMemberAsync(), At(2, 9), At(2, 10));
        await Client.PostAsync($"bookings/{bookingId}/cancel", null);

        HttpResponseMessage response = await RescheduleAsync(bookingId, At(3, 9), At(3, 10));

        await ShouldBeProblemAsync(response, HttpStatusCode.Conflict, "Bookings.AlreadyCancelled");
    }

    [Fact]
    public async Task Reschedule_started_booking_returns_400()
    {
        Guid bookingId = await CreateBookingAsync(await CreateRoomAsync(), await RegisterMemberAsync(), At(2, 9), At(2, 10));
        Clock.SetUtcNow(At(2, 9, 15));

        HttpResponseMessage response = await RescheduleAsync(bookingId, At(3, 9), At(3, 10));

        await ShouldBeProblemAsync(response, HttpStatusCode.BadRequest, "Bookings.AlreadyStarted");
    }

    [Fact]
    public async Task Reschedule_into_the_past_returns_400()
    {
        Guid bookingId = await CreateBookingAsync(await CreateRoomAsync(), await RegisterMemberAsync(), At(2, 9), At(2, 10));
        Clock.SetUtcNow(At(1, 12));

        HttpResponseMessage response = await RescheduleAsync(bookingId, At(1, 9), At(1, 10));

        await ShouldBeProblemAsync(response, HttpStatusCode.BadRequest, "Bookings.StartInPast");
    }
}
