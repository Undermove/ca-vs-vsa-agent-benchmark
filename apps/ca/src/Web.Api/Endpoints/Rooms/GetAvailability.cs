using Application.Abstractions.Messaging;
using Application.Rooms.GetAvailability;
using SharedKernel;
using Web.Api.Extensions;
using Web.Api.Infrastructure;

namespace Web.Api.Endpoints.Rooms;

internal sealed class GetAvailability : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("rooms/{roomId:guid}/availability", async (
            Guid roomId,
            DateOnly date,
            IQueryHandler<GetRoomAvailabilityQuery, RoomAvailabilityResponse> handler,
            CancellationToken cancellationToken) =>
        {
            var query = new GetRoomAvailabilityQuery(roomId, date);

            Result<RoomAvailabilityResponse> result = await handler.Handle(query, cancellationToken);

            return result.Match(Results.Ok, CustomResults.Problem);
        })
        .WithTags(Tags.Rooms);
    }
}
