using Application.Abstractions.Messaging;
using Application.Rooms.Update;
using SharedKernel;
using Web.Api.Extensions;
using Web.Api.Infrastructure;

namespace Web.Api.Endpoints.Rooms;

internal sealed class Update : IEndpoint
{
    public sealed record Request(string Name, int Capacity, decimal HourlyRate);

    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPut("rooms/{roomId:guid}", async (
            Guid roomId,
            Request request,
            ICommandHandler<UpdateRoomCommand> handler,
            CancellationToken cancellationToken) =>
        {
            var command = new UpdateRoomCommand(roomId, request.Name, request.Capacity, request.HourlyRate);

            Result result = await handler.Handle(command, cancellationToken);

            return result.Match(Results.NoContent, CustomResults.Problem);
        })
        .WithTags(Tags.Rooms);
    }
}
