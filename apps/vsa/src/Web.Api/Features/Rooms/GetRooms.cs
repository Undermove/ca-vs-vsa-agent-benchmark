using Microsoft.EntityFrameworkCore;
using Web.Api.Common;
using Web.Api.Common.Endpoints;
using Web.Api.Common.Extensions;
using Web.Api.Common.Messaging;
using Web.Api.Database;

namespace Web.Api.Features.Rooms;

public static class GetRooms
{
    public sealed record Query(int? MinCapacity) : IQuery<List<Response>>;

    public sealed record Response(Guid Id, string Name, int Capacity, decimal HourlyRate, bool IsActive);

    internal sealed class Handler(ApplicationDbContext context) : IQueryHandler<Query, List<Response>>
    {
        public async Task<Result<List<Response>>> Handle(Query query, CancellationToken cancellationToken)
        {
            IQueryable<Room> rooms = context.Rooms
                .AsNoTracking()
                .Where(r => r.IsActive);

            if (query.MinCapacity is int minCapacity)
            {
                rooms = rooms.Where(r => r.Capacity >= minCapacity);
            }

            List<Response> response = await rooms
                .OrderBy(r => r.Name)
                .Select(r => new Response(r.Id, r.Name, r.Capacity, r.HourlyRate, r.IsActive))
                .ToListAsync(cancellationToken);

            return response;
        }
    }

    public sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app)
        {
            app.MapGet("rooms", async (
                int? minCapacity,
                IQueryHandler<Query, List<Response>> handler,
                CancellationToken cancellationToken) =>
            {
                Result<List<Response>> result = await handler.Handle(new Query(minCapacity), cancellationToken);

                return result.Match(Results.Ok, CustomResults.Problem);
            })
            .WithTags(Tags.Rooms);
        }
    }
}
