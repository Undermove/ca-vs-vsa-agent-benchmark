using System.Net;
using System.Net.Http.Json;
using AcceptanceTests.Infrastructure;
using Shouldly;

namespace AcceptanceTests.Tasks;

[Trait("Category", "T02")]
public sealed class T02MemberTierTests(AppFactory factory) : ApiTest(factory)
{
    private sealed record TieredMemberDto(Guid Id, string Email, string Name, string Tier);

    private async Task<Guid> RegisterWithTierAsync(string tier) =>
        await ReadIdAsync(await Client.PostAsJsonAsync(
            "members",
            new { email = $"{Guid.NewGuid():N}@example.com", name = "Tiered", tier }));

    private async Task<string> GetTierAsync(Guid memberId) =>
        (await ReadOkAsync<TieredMemberDto>(await Client.GetAsync($"members/{memberId}"))).Tier;

    [Fact]
    public async Task Members_default_to_standard()
    {
        Guid memberId = await RegisterMemberAsync();

        (await GetTierAsync(memberId)).ShouldBe("Standard");
    }

    [Fact]
    public async Task Members_can_register_as_premium()
    {
        Guid memberId = await RegisterWithTierAsync("Premium");

        (await GetTierAsync(memberId)).ShouldBe("Premium");
    }

    [Fact]
    public async Task Register_with_unknown_tier_returns_400()
    {
        HttpResponseMessage response = await Client.PostAsJsonAsync(
            "members",
            new { email = $"{Guid.NewGuid():N}@example.com", name = "Tiered", tier = "Platinum" });

        await ShouldBeStatusAsync(response, HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Tier_can_be_changed()
    {
        Guid memberId = await RegisterMemberAsync();

        HttpResponseMessage response = await Client.PutAsJsonAsync($"members/{memberId}/tier", new { tier = "Premium" });

        await ShouldBeStatusAsync(response, HttpStatusCode.NoContent);
        (await GetTierAsync(memberId)).ShouldBe("Premium");

        await Client.PutAsJsonAsync($"members/{memberId}/tier", new { tier = "Standard" });
        (await GetTierAsync(memberId)).ShouldBe("Standard");
    }

    [Fact]
    public async Task Change_tier_of_unknown_member_returns_404()
    {
        HttpResponseMessage response = await Client.PutAsJsonAsync($"members/{Guid.NewGuid()}/tier", new { tier = "Premium" });

        await ShouldBeProblemAsync(response, HttpStatusCode.NotFound, "Members.NotFound");
    }

    [Fact]
    public async Task Change_to_unknown_tier_returns_400()
    {
        Guid memberId = await RegisterMemberAsync();

        HttpResponseMessage response = await Client.PutAsJsonAsync($"members/{memberId}/tier", new { tier = "Gold" });

        await ShouldBeStatusAsync(response, HttpStatusCode.BadRequest);
        (await GetTierAsync(memberId)).ShouldBe("Standard");
    }

    [Theory]
    [InlineData(40, 60, 32)]       // 40.00 regular -> 32.00
    [InlineData(33.33, 90, 40.00)] // 49.995 regular -> 39.996 -> 40.00 (round once, after the discount)
    [InlineData(12.25, 30, 4.90)]  // 6.125 regular -> 4.90
    public async Task Premium_members_pay_20_percent_less(double rate, int minutes, double expected)
    {
        Guid roomId = await CreateRoomAsync(hourlyRate: decimal.Round((decimal)rate, 2));
        Guid memberId = await RegisterWithTierAsync("Premium");

        Guid bookingId = await CreateBookingAsync(roomId, memberId, At(2, 9), At(2, 9).AddMinutes(minutes));

        (await GetBookingAsync(bookingId)).TotalPrice.ShouldBe(decimal.Round((decimal)expected, 2));
    }

    [Fact]
    public async Task Standard_members_pay_the_regular_price()
    {
        Guid roomId = await CreateRoomAsync(hourlyRate: 33.33m);

        Guid bookingId = await CreateBookingAsync(roomId, await RegisterWithTierAsync("Standard"), At(2, 9), At(2, 10, 30));

        (await GetBookingAsync(bookingId)).TotalPrice.ShouldBe(50.00m);
    }

    [Fact]
    public async Task Changing_tier_does_not_reprice_existing_bookings()
    {
        Guid roomId = await CreateRoomAsync(hourlyRate: 50m);
        Guid memberId = await RegisterMemberAsync();
        Guid standardBooking = await CreateBookingAsync(roomId, memberId, At(2, 9), At(2, 10));

        await Client.PutAsJsonAsync($"members/{memberId}/tier", new { tier = "Premium" });
        Guid premiumBooking = await CreateBookingAsync(roomId, memberId, At(3, 9), At(3, 10));
        await Client.PutAsJsonAsync($"members/{memberId}/tier", new { tier = "Standard" });

        (await GetBookingAsync(standardBooking)).TotalPrice.ShouldBe(50m);
        (await GetBookingAsync(premiumBooking)).TotalPrice.ShouldBe(40m);
    }
}
