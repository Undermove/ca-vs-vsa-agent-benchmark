using Microsoft.EntityFrameworkCore;
using Web.Api.Common;
using Web.Api.Common.Endpoints;
using Web.Api.Common.Extensions;
using Web.Api.Common.Messaging;
using Web.Api.Database;

namespace Web.Api.Features.Rooms;

public static class GetRoomById
{
    public sealed record Query(Guid RoomId) : IQuery<Response>;

    public sealed record Response(Guid Id, string Name, int Capacity, decimal HourlyRate, bool IsActive);

    internal sealed class Handler(ApplicationDbContext context) : IQueryHandler<Query, Response>
    {
        public async Task<Result<Response>> Handle(Query query, CancellationToken cancellationToken)
        {
            Response? room = await context.Rooms
                .AsNoTracking()
                .Where(r => r.Id == query.RoomId)
                .Select(r => new Response(r.Id, r.Name, r.Capacity, r.HourlyRate, r.IsActive))
                .SingleOrDefaultAsync(cancellationToken);

            if (room is null)
            {
                return Result.Failure<Response>(RoomErrors.NotFound(query.RoomId));
            }

            return room;
        }
    }

    public sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app)
        {
            app.MapGet("rooms/{roomId:guid}", async (
                Guid roomId,
                IQueryHandler<Query, Response> handler,
                CancellationToken cancellationToken) =>
            {
                Result<Response> result = await handler.Handle(new Query(roomId), cancellationToken);

                return result.Match(Results.Ok, CustomResults.Problem);
            })
            .WithTags(Tags.Rooms);
        }
    }
}
