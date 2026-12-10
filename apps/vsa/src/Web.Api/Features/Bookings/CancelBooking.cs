using Microsoft.EntityFrameworkCore;
using Web.Api.Common;
using Web.Api.Common.Endpoints;
using Web.Api.Common.Extensions;
using Web.Api.Common.Messaging;
using Web.Api.Database;

namespace Web.Api.Features.Bookings;

public static class CancelBooking
{
    public sealed record Command(Guid BookingId) : ICommand;

    internal sealed class Handler(ApplicationDbContext context, TimeProvider timeProvider) : ICommandHandler<Command>
    {
        public async Task<Result> Handle(Command command, CancellationToken cancellationToken)
        {
            Booking? booking = await context.Bookings
                .SingleOrDefaultAsync(b => b.Id == command.BookingId, cancellationToken);

            if (booking is null)
            {
                return Result.Failure(BookingErrors.NotFound(command.BookingId));
            }

            Result result = booking.Cancel(timeProvider.GetUtcNow().UtcDateTime);

            if (result.IsFailure)
            {
                return result;
            }

            await context.SaveChangesAsync(cancellationToken);

            return Result.Success();
        }
    }

    public sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app)
        {
            app.MapPost("bookings/{bookingId:guid}/cancel", async (
                Guid bookingId,
                ICommandHandler<Command> handler,
                CancellationToken cancellationToken) =>
            {
                Result result = await handler.Handle(new Command(bookingId), cancellationToken);

                return result.Match(Results.NoContent, CustomResults.Problem);
            })
            .WithTags(Tags.Bookings);
        }
    }
}
