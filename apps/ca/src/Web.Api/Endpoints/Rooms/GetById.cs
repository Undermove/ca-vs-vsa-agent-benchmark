using Application.Abstractions.Messaging;
using Application.Rooms;
using Application.Rooms.GetById;
using SharedKernel;
using Web.Api.Extensions;
using Web.Api.Infrastructure;

namespace Web.Api.Endpoints.Rooms;

internal sealed class GetById : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("rooms/{roomId:guid}", async (
            Guid roomId,
            IQueryHandler<GetRoomByIdQuery, RoomResponse> handler,
            CancellationToken cancellationToken) =>
        {
            var query = new GetRoomByIdQuery(roomId);

            Result<RoomResponse> result = await handler.Handle(query, cancellationToken);

            return result.Match(Results.Ok, CustomResults.Problem);
        })
        .WithTags(Tags.Rooms);
    }
}
