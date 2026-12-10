using Application.Abstractions.Messaging;
using Application.Rooms.Deactivate;
using SharedKernel;
using Web.Api.Extensions;
using Web.Api.Infrastructure;

namespace Web.Api.Endpoints.Rooms;

internal sealed class Deactivate : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("rooms/{roomId:guid}/deactivate", async (
            Guid roomId,
            ICommandHandler<DeactivateRoomCommand> handler,
            CancellationToken cancellationToken) =>
        {
            var command = new DeactivateRoomCommand(roomId);

            Result result = await handler.Handle(command, cancellationToken);

            return result.Match(Results.NoContent, CustomResults.Problem);
        })
        .WithTags(Tags.Rooms);
    }
}
