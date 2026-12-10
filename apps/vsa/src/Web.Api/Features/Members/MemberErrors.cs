using Web.Api.Common;

namespace Web.Api.Features.Members;

public static class MemberErrors
{
    public static Error NotFound(Guid memberId) => Error.NotFound(
        "Members.NotFound",
        $"The member with the Id = '{memberId}' was not found.");

    public static readonly Error EmailNotUnique = Error.Conflict(
        "Members.EmailNotUnique",
        "The provided email is already registered.");
}
