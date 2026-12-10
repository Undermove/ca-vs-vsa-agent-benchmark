using Application.Abstractions.Messaging;
using Application.Rooms.Create;
using SharedKernel;
using Web.Api.Extensions;
using Web.Api.Infrastructure;

namespace Web.Api.Endpoints.Rooms;

internal sealed class Create : IEndpoint
{
    public sealed record Request(string Name, int Capacity, decimal HourlyRate);

    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("rooms", async (
            Request request,
            ICommandHandler<CreateRoomCommand, Guid> handler,
            CancellationToken cancellationToken) =>
        {
            var command = new CreateRoomCommand(request.Name, request.Capacity, request.HourlyRate);

            Result<Guid> result = await handler.Handle(command, cancellationToken);

            return result.Match(Results.Ok, CustomResults.Problem);
        })
        .WithTags(Tags.Rooms);
    }
}
