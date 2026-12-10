using Application.Abstractions.Messaging;

namespace Application.Members.GetById;

public sealed record GetMemberByIdQuery(Guid MemberId) : IQuery<MemberResponse>;
