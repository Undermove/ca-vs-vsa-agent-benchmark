using Microsoft.EntityFrameworkCore;
using Web.Api.Common;
using Web.Api.Common.Endpoints;
using Web.Api.Common.Extensions;
using Web.Api.Common.Messaging;
using Web.Api.Database;

namespace Web.Api.Features.Members;

public static class GetMemberById
{
    public sealed record Query(Guid MemberId) : IQuery<Response>;

    public sealed record Response(Guid Id, string Email, string Name);

    internal sealed class Handler(ApplicationDbContext context) : IQueryHandler<Query, Response>
    {
        public async Task<Result<Response>> Handle(Query query, CancellationToken cancellationToken)
        {
            Response? member = await context.Members
                .AsNoTracking()
                .Where(m => m.Id == query.MemberId)
                .Select(m => new Response(m.Id, m.Email, m.Name))
                .SingleOrDefaultAsync(cancellationToken);

            if (member is null)
            {
                return Result.Failure<Response>(MemberErrors.NotFound(query.MemberId));
            }

            return member;
        }
    }

    public sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app)
        {
            app.MapGet("members/{memberId:guid}", async (
                Guid memberId,
                IQueryHandler<Query, Response> handler,
                CancellationToken cancellationToken) =>
            {
                Result<Response> result = await handler.Handle(new Query(memberId), cancellationToken);

                return result.Match(Results.Ok, CustomResults.Problem);
            })
            .WithTags(Tags.Members);
        }
    }
}
