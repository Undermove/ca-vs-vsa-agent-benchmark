using System.Net;
using AcceptanceTests.Infrastructure;

namespace AcceptanceTests.Tasks;

[Trait("Category", "T03")]
public sealed class T03BackToBackTests(AppFactory factory) : ApiTest(factory)
{
    [Fact]
    public async Task Booking_that_starts_when_another_ends_is_accepted()
    {
        Guid roomId = await CreateRoomAsync();
        Guid memberId = await RegisterMemberAsync();
        await CreateBookingAsync(roomId, memberId, At(2, 9), At(2, 10));

        await CreateBookingAsync(roomId, memberId, At(2, 10), At(2, 11));
    }

    [Fact]
    public async Task Booking_that_ends_when_another_starts_is_accepted()
    {
        Guid roomId = await CreateRoomAsync();
        Guid memberId = await RegisterMemberAsync();
        await CreateBookingAsync(roomId, memberId, At(2, 9), At(2, 10));

        await CreateBookingAsync(roomId, memberId, At(2, 8), At(2, 9));
    }

    [Fact]
    public async Task Booking_squeezed_exactly_between_two_others_is_accepted()
    {
        Guid roomId = await CreateRoomAsync();
        Guid memberId = await RegisterMemberAsync();
        await CreateBookingAsync(roomId, memberId, At(2, 8), At(2, 9));
        await CreateBookingAsync(roomId, memberId, At(2, 10), At(2, 11));

        await CreateBookingAsync(roomId, memberId, At(2, 9), At(2, 10));
    }

    [Theory]
    [InlineData(9, 30, 10, 30)]
    [InlineData(8, 30, 9, 30)]
    [InlineData(9, 0, 10, 0)]
    [InlineData(8, 0, 11, 0)]
    public async Task Genuine_overlaps_are_still_rejected(int sh, int sm, int eh, int em)
    {
        Guid roomId = await CreateRoomAsync();
        Guid memberId = await RegisterMemberAsync();
        await CreateBookingAsync(roomId, memberId, At(2, 9), At(2, 10));

        HttpResponseMessage response = await PostBookingAsync(roomId, memberId, At(2, sh, sm), At(2, eh, em));

        await ShouldBeProblemAsync(response, HttpStatusCode.Conflict, "Bookings.Overlap");
    }

    [Fact]
    public async Task Cancelled_bookings_still_do_not_block()
    {
        Guid roomId = await CreateRoomAsync();
        Guid memberId = await RegisterMemberAsync();
        Guid cancelled = await CreateBookingAsync(roomId, memberId, At(2, 9), At(2, 11));
        await Client.PostAsync($"bookings/{cancelled}/cancel", null);

        await CreateBookingAsync(roomId, memberId, At(2, 9, 30), At(2, 10, 30));
    }
}
