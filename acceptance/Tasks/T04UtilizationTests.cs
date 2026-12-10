using System.Net;
using AcceptanceTests.Infrastructure;
using Shouldly;

namespace AcceptanceTests.Tasks;

[Trait("Category", "T04")]
public sealed class T04UtilizationTests(AppFactory factory) : ApiTest(factory)
{
    private sealed record UtilizationDto(
        Guid RoomId,
        DateOnly From,
        DateOnly To,
        decimal BookedHours,
        decimal OpenHours,
        decimal UtilizationPercent,
        decimal Revenue,
        int BookingCount);

    private Task<HttpResponseMessage> GetUtilizationAsync(Guid roomId, DateOnly from, DateOnly to) =>
        Client.GetAsync($"rooms/{roomId}/utilization?from={from:yyyy-MM-dd}&to={to:yyyy-MM-dd}");

    [Fact]
    public async Task Report_sums_confirmed_bookings_that_start_in_the_range()
    {
        Guid roomId = await CreateRoomAsync(hourlyRate: 50m);
        Guid otherRoomId = await CreateRoomAsync(hourlyRate: 50m);
        Guid memberId = await RegisterMemberAsync();
        await CreateBookingAsync(roomId, memberId, At(1, 9), At(1, 11));          // first day of range: 2h, 100
        await CreateBookingAsync(roomId, memberId, At(3, 13), At(3, 14, 30));     // 1.5h, 75
        await CreateBookingAsync(roomId, memberId, At(7, 8), At(7, 9));           // last day of range: 1h, 50
        Guid cancelled = await CreateBookingAsync(roomId, memberId, At(4, 9), At(4, 11));
        await Client.PostAsync($"bookings/{cancelled}/cancel", null);
        await CreateBookingAsync(roomId, memberId, At(8, 9), At(8, 12));          // after the range
        await CreateBookingAsync(otherRoomId, memberId, At(2, 9), At(2, 12));     // other room

        UtilizationDto report = await ReadOkAsync<UtilizationDto>(await GetUtilizationAsync(roomId, Day(1), Day(7)));

        report.RoomId.ShouldBe(roomId);
        report.From.ShouldBe(Day(1));
        report.To.ShouldBe(Day(7));
        report.BookedHours.ShouldBe(4.5m);
        report.OpenHours.ShouldBe(84m);
        report.UtilizationPercent.ShouldBe(5.36m); // 4.5 / 84 * 100 = 5.357...
        report.Revenue.ShouldBe(225m);
        report.BookingCount.ShouldBe(3);
    }

    [Fact]
    public async Task Single_day_report()
    {
        Guid roomId = await CreateRoomAsync(hourlyRate: 10m);
        Guid memberId = await RegisterMemberAsync();
        await CreateBookingAsync(roomId, memberId, At(2, 8), At(2, 12));
        await CreateBookingAsync(roomId, memberId, At(2, 14), At(2, 20));

        UtilizationDto report = await ReadOkAsync<UtilizationDto>(await GetUtilizationAsync(roomId, Day(2), Day(2)));

        report.BookedHours.ShouldBe(10m);
        report.OpenHours.ShouldBe(12m);
        report.UtilizationPercent.ShouldBe(83.33m);
        report.Revenue.ShouldBe(100m);
        report.BookingCount.ShouldBe(2);
    }

    [Fact]
    public async Task Empty_range_reports_zeros()
    {
        Guid roomId = await CreateRoomAsync();

        UtilizationDto report = await ReadOkAsync<UtilizationDto>(await GetUtilizationAsync(roomId, Day(10), Day(11)));

        report.BookedHours.ShouldBe(0m);
        report.OpenHours.ShouldBe(24m);
        report.UtilizationPercent.ShouldBe(0m);
        report.Revenue.ShouldBe(0m);
        report.BookingCount.ShouldBe(0);
    }

    [Fact]
    public async Task Range_of_92_days_is_allowed()
    {
        Guid roomId = await CreateRoomAsync();

        UtilizationDto report = await ReadOkAsync<UtilizationDto>(await GetUtilizationAsync(roomId, Day(0), Day(91)));

        report.OpenHours.ShouldBe(1104m);
    }

    [Fact]
    public async Task Range_longer_than_92_days_returns_400()
    {
        HttpResponseMessage response = await GetUtilizationAsync(await CreateRoomAsync(), Day(0), Day(92));

        await ShouldBeValidationErrorAsync(response);
    }

    [Fact]
    public async Task From_after_to_returns_400()
    {
        HttpResponseMessage response = await GetUtilizationAsync(await CreateRoomAsync(), Day(5), Day(4));

        await ShouldBeValidationErrorAsync(response);
    }

    [Fact]
    public async Task Unknown_room_returns_404()
    {
        HttpResponseMessage response = await GetUtilizationAsync(Guid.NewGuid(), Day(1), Day(2));

        await ShouldBeProblemAsync(response, HttpStatusCode.NotFound, "Rooms.NotFound");
    }
}
