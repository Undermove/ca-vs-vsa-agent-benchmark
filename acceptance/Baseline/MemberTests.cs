using System.Net;
using System.Net.Http.Json;
using AcceptanceTests.Infrastructure;
using Shouldly;

namespace AcceptanceTests.Baseline;

[Trait("Category", "Baseline")]
public sealed class MemberTests(AppFactory factory) : ApiTest(factory)
{
    [Fact]
    public async Task Register_stores_trimmed_lower_case_email()
    {
        string local = Guid.NewGuid().ToString("N");

        Guid memberId = await RegisterMemberAsync($"  {local.ToUpperInvariant()}@Example.COM ", "Ada Lovelace");

        MemberDto member = await ReadOkAsync<MemberDto>(await Client.GetAsync($"members/{memberId}"));
        member.ShouldBe(new MemberDto(memberId, $"{local}@example.com", "Ada Lovelace"));
    }

    [Fact]
    public async Task Register_rejects_duplicate_email_ignoring_case()
    {
        string email = $"{Guid.NewGuid():N}@example.com";
        await RegisterMemberAsync(email);

        HttpResponseMessage response = await Client.PostAsJsonAsync(
            "members",
            new { email = email.ToUpperInvariant(), name = "Copycat" });

        await ShouldBeProblemAsync(response, HttpStatusCode.Conflict, "Members.EmailNotUnique");
    }

    [Theory]
    [InlineData("not-an-email", "Name")]
    [InlineData("", "Name")]
    [InlineData("VALID", "")]
    [InlineData("VALID", "TOO_LONG")]
    [InlineData("TOO_LONG", "Name")]
    public async Task Register_rejects_invalid_input(string email, string name)
    {
        email = email switch
        {
            "VALID" => $"{Guid.NewGuid():N}@example.com",
            "TOO_LONG" => new string('a', 190) + "@example.com",
            _ => email
        };
        name = name == "TOO_LONG" ? new string('n', 101) : name;

        HttpResponseMessage response = await Client.PostAsJsonAsync("members", new { email, name });

        await ShouldBeValidationErrorAsync(response);
    }

    [Fact]
    public async Task Get_unknown_member_returns_404()
    {
        HttpResponseMessage response = await Client.GetAsync($"members/{Guid.NewGuid()}");

        await ShouldBeProblemAsync(response, HttpStatusCode.NotFound, "Members.NotFound");
    }
}
