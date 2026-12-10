using Application.Abstractions.Messaging;
using Application.Bookings.Create;
using SharedKernel;
using Web.Api.Extensions;
using Web.Api.Infrastructure;

namespace Web.Api.Endpoints.Bookings;

internal sealed class Create : IEndpoint
{
    public sealed record Request(Guid RoomId, Guid MemberId, DateTime Start, DateTime End, int Attendees);

    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("bookings", async (
            Request request,
            ICommandHandler<CreateBookingCommand, Guid> handler,
            CancellationToken cancellationToken) =>
        {
            var command = new CreateBookingCommand(
                request.RoomId,
                request.MemberId,
                request.Start,
                request.End,
                request.Attendees);

            Result<Guid> result = await handler.Handle(command, cancellationToken);

            return result.Match(Results.Ok, CustomResults.Problem);
        })
        .WithTags(Tags.Bookings);
    }
}
