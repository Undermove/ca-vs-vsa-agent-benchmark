using Application.Abstractions.Messaging;
using Application.Members;
using Application.Members.GetById;
using SharedKernel;
using Web.Api.Extensions;
using Web.Api.Infrastructure;

namespace Web.Api.Endpoints.Members;

internal sealed class GetById : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("members/{memberId:guid}", async (
            Guid memberId,
            IQueryHandler<GetMemberByIdQuery, MemberResponse> handler,
            CancellationToken cancellationToken) =>
        {
            var query = new GetMemberByIdQuery(memberId);

            Result<MemberResponse> result = await handler.Handle(query, cancellationToken);

            return result.Match(Results.Ok, CustomResults.Problem);
        })
        .WithTags(Tags.Members);
    }
}
