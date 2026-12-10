using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Shouldly;

namespace AcceptanceTests.Infrastructure;

[Collection(nameof(AppCollection))]
public abstract class ApiTest
{
    /// <summary>"Now" at the start of every test. Bookings are made on the days after it.</summary>
    public static readonly DateTimeOffset Epoch = new(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);

    protected static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    protected ApiTest(AppFactory factory)
    {
        Client = factory.CreateClient();
        Clock = factory.Clock;
        Clock.SetUtcNow(Epoch);
    }

    protected HttpClient Client { get; }

    protected TestClock Clock { get; }

    /// <summary>UTC timestamp on day <paramref name="day"/> after the epoch, e.g. At(1, 9) = 2030-01-02T09:00Z.</summary>
    protected static DateTime At(int day, int hour, int minute = 0) =>
        Epoch.UtcDateTime.Date.AddDays(day).AddHours(hour).AddMinutes(minute);

    protected static DateOnly Day(int day) => DateOnly.FromDateTime(Epoch.UtcDateTime.AddDays(day));

    protected static string Unique(string prefix) => $"{prefix}-{Guid.NewGuid():N}";

    // ---------- Rooms ----------

    protected async Task<Guid> CreateRoomAsync(int capacity = 10, decimal hourlyRate = 50m, string? name = null)
    {
        HttpResponseMessage response = await Client.PostAsJsonAsync(
            "rooms",
            new { name = name ?? Unique("Room"), capacity, hourlyRate });

        return await ReadIdAsync(response);
    }

    protected async Task<RoomDto> GetRoomAsync(Guid roomId) =>
        await ReadOkAsync<RoomDto>(await Client.GetAsync($"rooms/{roomId}"));

    // ---------- Members ----------

    protected async Task<Guid> RegisterMemberAsync(string? email = null, string name = "Test Member")
    {
        HttpResponseMessage response = await Client.PostAsJsonAsync(
            "members",
            new { email = email ?? $"{Guid.NewGuid():N}@example.com", name });

        return await ReadIdAsync(response);
    }

    // ---------- Bookings ----------

    protected Task<HttpResponseMessage> PostBookingAsync(
        Guid roomId,
        Guid memberId,
        DateTime start,
        DateTime end,
        int attendees = 2) =>
        Client.PostAsJsonAsync("bookings", new { roomId, memberId, start, end, attendees });

    protected async Task<Guid> CreateBookingAsync(
        Guid roomId,
        Guid memberId,
        DateTime start,
        DateTime end,
        int attendees = 2) =>
        await ReadIdAsync(await PostBookingAsync(roomId, memberId, start, end, attendees));

    protected async Task<BookingDto> GetBookingAsync(Guid bookingId) =>
        await ReadOkAsync<BookingDto>(await Client.GetAsync($"bookings/{bookingId}"));

    // ---------- Assertions ----------

    protected static async Task<Guid> ReadIdAsync(HttpResponseMessage response)
    {
        await ShouldBeStatusAsync(response, HttpStatusCode.OK);
        return await response.Content.ReadFromJsonAsync<Guid>(Json);
    }

    protected static async Task<T> ReadOkAsync<T>(HttpResponseMessage response)
    {
        await ShouldBeStatusAsync(response, HttpStatusCode.OK);
        T? value = await response.Content.ReadFromJsonAsync<T>(Json);
        return value ?? throw new ShouldAssertException("Response body was empty.");
    }

    protected static async Task ShouldBeStatusAsync(HttpResponseMessage response, HttpStatusCode expected)
    {
        if (response.StatusCode != expected)
        {
            string body = await response.Content.ReadAsStringAsync();
            throw new ShouldAssertException(
                $"{response.RequestMessage?.Method} {response.RequestMessage?.RequestUri?.PathAndQuery} " +
                $"returned {(int)response.StatusCode}, expected {(int)expected}. Body: {body}");
        }
    }

    /// <summary>Asserts a ProblemDetails response with the given status and error code (title).</summary>
    protected static async Task ShouldBeProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        await ShouldBeStatusAsync(response, status);
        ProblemDto? problem = await response.Content.ReadFromJsonAsync<ProblemDto>(Json);
        problem.ShouldNotBeNull();
        problem.Title.ShouldBe(code);
    }

    protected static Task ShouldBeValidationErrorAsync(HttpResponseMessage response) =>
        ShouldBeProblemAsync(response, HttpStatusCode.BadRequest, "Validation.General");
}
