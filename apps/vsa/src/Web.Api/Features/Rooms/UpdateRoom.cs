using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Web.Api.Common;
using Web.Api.Common.Endpoints;
using Web.Api.Common.Extensions;
using Web.Api.Common.Messaging;
using Web.Api.Database;

namespace Web.Api.Features.Rooms;

public static class UpdateRoom
{
    public sealed record Command(Guid RoomId, string Name, int Capacity, decimal HourlyRate) : ICommand;

    public sealed class Validator : AbstractValidator<Command>
    {
        public Validator()
        {
            RuleFor(c => c.RoomId).NotEmpty();
            RuleFor(c => c.Name).NotEmpty().MaximumLength(100);
            RuleFor(c => c.Capacity).InclusiveBetween(1, 50);
            RuleFor(c => c.HourlyRate).GreaterThan(0).LessThanOrEqualTo(1000);
        }
    }

    internal sealed class Handler(ApplicationDbContext context) : ICommandHandler<Command>
    {
        public async Task<Result> Handle(Command command, CancellationToken cancellationToken)
        {
            Room? room = await context.Rooms
                .SingleOrDefaultAsync(r => r.Id == command.RoomId, cancellationToken);

            if (room is null)
            {
                return Result.Failure(RoomErrors.NotFound(command.RoomId));
            }

            string normalizedName = command.Name.Trim().ToUpperInvariant();

#pragma warning disable CA1304, CA1311, CA1862 // EF Core translates ToUpper() to SQL upper().
            bool nameTaken = await context.Rooms
                .AnyAsync(r => r.Id != command.RoomId && r.Name.ToUpper() == normalizedName, cancellationToken);
#pragma warning restore CA1304, CA1311, CA1862

            if (nameTaken)
            {
                return Result.Failure(RoomErrors.NameNotUnique);
            }

            room.Update(command.Name, command.Capacity, command.HourlyRate);

            await context.SaveChangesAsync(cancellationToken);

            return Result.Success();
        }
    }

    public sealed class Endpoint : IEndpoint
    {
        public sealed record Request(string Name, int Capacity, decimal HourlyRate);

        public void MapEndpoint(IEndpointRouteBuilder app)
        {
            app.MapPut("rooms/{roomId:guid}", async (
                Guid roomId,
                Request request,
                ICommandHandler<Command> handler,
                CancellationToken cancellationToken) =>
            {
                var command = new Command(roomId, request.Name, request.Capacity, request.HourlyRate);

                Result result = await handler.Handle(command, cancellationToken);

                return result.Match(Results.NoContent, CustomResults.Problem);
            })
            .WithTags(Tags.Rooms);
        }
    }
}
