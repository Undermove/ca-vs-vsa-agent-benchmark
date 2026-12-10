using Application.Abstractions.Messaging;
using Application.Bookings;
using Application.Bookings.GetByMember;
using SharedKernel;
using Web.Api.Extensions;
using Web.Api.Infrastructure;

namespace Web.Api.Endpoints.Bookings;

internal sealed class GetByMember : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("members/{memberId:guid}/bookings", async (
            Guid memberId,
            IQueryHandler<GetMemberBookingsQuery, List<BookingResponse>> handler,
            CancellationToken cancellationToken) =>
        {
            var query = new GetMemberBookingsQuery(memberId);

            Result<List<BookingResponse>> result = await handler.Handle(query, cancellationToken);

            return result.Match(Results.Ok, CustomResults.Problem);
        })
        .WithTags(Tags.Bookings);
    }
}
