using Microsoft.EntityFrameworkCore;
using Web.Api.Common;
using Web.Api.Common.Endpoints;
using Web.Api.Common.Extensions;
using Web.Api.Common.Messaging;
using Web.Api.Database;
using Web.Api.Features.Bookings;

namespace Web.Api.Features.Rooms;

public static class DeactivateRoom
{
    public sealed record Command(Guid RoomId) : ICommand;

    internal sealed class Handler(ApplicationDbContext context, TimeProvider timeProvider) : ICommandHandler<Command>
    {
        public async Task<Result> Handle(Command command, CancellationToken cancellationToken)
        {
            Room? room = await context.Rooms
                .SingleOrDefaultAsync(r => r.Id == command.RoomId, cancellationToken);

            if (room is null)
            {
                return Result.Failure(RoomErrors.NotFound(command.RoomId));
            }

            DateTime utcNow = timeProvider.GetUtcNow().UtcDateTime;

            bool hasUpcomingBookings = await context.Bookings
                .AnyAsync(
                    b => b.RoomId == room.Id &&
                         b.Status == BookingStatus.Confirmed &&
                         b.End > utcNow,
                    cancellationToken);

            if (room.IsActive && hasUpcomingBookings)
            {
                return Result.Failure(RoomErrors.HasUpcomingBookings(room.Id));
            }

            Result result = room.Deactivate();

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
            app.MapPost("rooms/{roomId:guid}/deactivate", async (
                Guid roomId,
                ICommandHandler<Command> handler,
                CancellationToken cancellationToken) =>
            {
                Result result = await handler.Handle(new Command(roomId), cancellationToken);

                return result.Match(Results.NoContent, CustomResults.Problem);
            })
            .WithTags(Tags.Rooms);
        }
    }
}
