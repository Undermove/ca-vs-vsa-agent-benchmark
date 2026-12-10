using Application.Abstractions.Messaging;
using Application.Bookings;
using Application.Bookings.GetById;
using SharedKernel;
using Web.Api.Extensions;
using Web.Api.Infrastructure;

namespace Web.Api.Endpoints.Bookings;

internal sealed class GetById : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("bookings/{bookingId:guid}", async (
            Guid bookingId,
            IQueryHandler<GetBookingByIdQuery, BookingResponse> handler,
            CancellationToken cancellationToken) =>
        {
            var query = new GetBookingByIdQuery(bookingId);

            Result<BookingResponse> result = await handler.Handle(query, cancellationToken);

            return result.Match(Results.Ok, CustomResults.Problem);
        })
        .WithTags(Tags.Bookings);
    }
}
