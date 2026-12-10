using Application.Abstractions.Data;
using Application.Abstractions.Messaging;
using Domain.Members;
using Microsoft.EntityFrameworkCore;
using SharedKernel;

namespace Application.Members.GetById;

internal sealed class GetMemberByIdQueryHandler(IApplicationDbContext context)
    : IQueryHandler<GetMemberByIdQuery, MemberResponse>
{
    public async Task<Result<MemberResponse>> Handle(GetMemberByIdQuery query, CancellationToken cancellationToken)
    {
        MemberResponse? member = await context.Members
            .AsNoTracking()
            .Where(m => m.Id == query.MemberId)
            .Select(m => new MemberResponse(m.Id, m.Email, m.Name))
            .SingleOrDefaultAsync(cancellationToken);

        if (member is null)
        {
            return Result.Failure<MemberResponse>(MemberErrors.NotFound(query.MemberId));
        }

        return member;
    }
}
