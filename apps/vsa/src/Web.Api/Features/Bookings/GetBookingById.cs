using Microsoft.EntityFrameworkCore;
using Web.Api.Common;
using Web.Api.Common.Endpoints;
using Web.Api.Common.Extensions;
using Web.Api.Common.Messaging;
using Web.Api.Database;

namespace Web.Api.Features.Bookings;

public static class GetBookingById
{
    public sealed record Query(Guid BookingId) : IQuery<Response>;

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

    internal sealed class Handler(ApplicationDbContext context) : IQueryHandler<Query, Response>
    {
        public async Task<Result<Response>> Handle(Query query, CancellationToken cancellationToken)
        {
            Response? booking = await context.Bookings
                .AsNoTracking()
                .Where(b => b.Id == query.BookingId)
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
                .SingleOrDefaultAsync(cancellationToken);

            if (booking is null)
            {
                return Result.Failure<Response>(BookingErrors.NotFound(query.BookingId));
            }

            return booking;
        }
    }

    public sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app)
        {
            app.MapGet("bookings/{bookingId:guid}", async (
                Guid bookingId,
                IQueryHandler<Query, Response> handler,
                CancellationToken cancellationToken) =>
            {
                Result<Response> result = await handler.Handle(new Query(bookingId), cancellationToken);

                return result.Match(Results.Ok, CustomResults.Problem);
            })
            .WithTags(Tags.Bookings);
        }
    }
}
