using Application.Abstractions.Messaging;
using Application.Rooms;
using Application.Rooms.Get;
using SharedKernel;
using Web.Api.Extensions;
using Web.Api.Infrastructure;

namespace Web.Api.Endpoints.Rooms;

internal sealed class Get : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("rooms", async (
            int? minCapacity,
            IQueryHandler<GetRoomsQuery, List<RoomResponse>> handler,
            CancellationToken cancellationToken) =>
        {
            var query = new GetRoomsQuery(minCapacity);

            Result<List<RoomResponse>> result = await handler.Handle(query, cancellationToken);

            return result.Match(Results.Ok, CustomResults.Problem);
        })
        .WithTags(Tags.Rooms);
    }
}
