namespace Web.Api.Features.Members;

public sealed class Member
{
    private Member()
    {
    }

    public Guid Id { get; private set; }

    public string Email { get; private set; }

    public string Name { get; private set; }

    public static Member Create(string email, string name)
    {
        return new Member
        {
            Id = Guid.NewGuid(),
            Email = NormalizeEmail(email),
            Name = name.Trim()
        };
    }

#pragma warning disable CA1308 // Emails are stored lower-cased by design.
    public static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();
#pragma warning restore CA1308
}
