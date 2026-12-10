using Microsoft.EntityFrameworkCore;
using Web.Api.Common;
using Web.Api.Common.Endpoints;
using Web.Api.Common.Extensions;
using Web.Api.Common.Messaging;
using Web.Api.Database;
using Web.Api.Features.Members;

namespace Web.Api.Features.Bookings;

public static class GetMemberBookings
{
    public sealed record Query(Guid MemberId) : IQuery<List<Response>>;

    public sealed record Response(
        Guid Id,
        Guid RoomId,
        Guid MemberId,
        DateTime Start,
        DateTime End,
        int Attendees,
        BookingStatus Status,
        decimal TotalPrice,
        DateTime CreatedAt,
        DateTime? CancelledAt);

    internal sealed class Handler(ApplicationDbContext context) : IQueryHandler<Query, List<Response>>
    {
        public async Task<Result<List<Response>>> Handle(Query query, CancellationToken cancellationToken)
        {
            if (!await context.Members.AnyAsync(m => m.Id == query.MemberId, cancellationToken))
            {
                return Result.Failure<List<Response>>(MemberErrors.NotFound(query.MemberId));
            }

            List<Response> bookings = await context.Bookings
                .AsNoTracking()
                .Where(b => b.MemberId == query.MemberId)
                .OrderBy(b => b.Start)
                .Select(b => new Response(
                    b.Id,
                    b.RoomId,
                    b.MemberId,
                    b.Start,
                    b.End,
                    b.Attendees,
                    b.Status,
                    b.TotalPrice,
                    b.CreatedAt,
                    b.CancelledAt))
                .ToListAsync(cancellationToken);

            return bookings;
        }
    }

    public sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app)
        {
            app.MapGet("members/{memberId:guid}/bookings", async (
                Guid memberId,
                IQueryHandler<Query, List<Response>> handler,
                CancellationToken cancellationToken) =>
            {
                Result<List<Response>> result = await handler.Handle(new Query(memberId), cancellationToken);

                return result.Match(Results.Ok, CustomResults.Problem);
            })
            .WithTags(Tags.Bookings);
        }
    }
}
