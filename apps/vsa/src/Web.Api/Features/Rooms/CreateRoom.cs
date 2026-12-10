using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Web.Api.Common;
using Web.Api.Common.Endpoints;
using Web.Api.Common.Extensions;
using Web.Api.Common.Messaging;
using Web.Api.Database;

namespace Web.Api.Features.Rooms;

public static class CreateRoom
{
    public sealed record Command(string Name, int Capacity, decimal HourlyRate) : ICommand<Guid>;

    public sealed class Validator : AbstractValidator<Command>
    {
        public Validator()
        {
            RuleFor(c => c.Name).NotEmpty().MaximumLength(100);
            RuleFor(c => c.Capacity).InclusiveBetween(1, 50);
            RuleFor(c => c.HourlyRate).GreaterThan(0).LessThanOrEqualTo(1000);
        }
    }

    internal sealed class Handler(ApplicationDbContext context) : ICommandHandler<Command, Guid>
    {
        public async Task<Result<Guid>> Handle(Command command, CancellationToken cancellationToken)
        {
            string normalizedName = command.Name.Trim().ToUpperInvariant();

#pragma warning disable CA1304, CA1311, CA1862 // EF Core translates ToUpper() to SQL upper().
            bool nameTaken = await context.Rooms
                .AnyAsync(r => r.Name.ToUpper() == normalizedName, cancellationToken);
#pragma warning restore CA1304, CA1311, CA1862

            if (nameTaken)
            {
                return Result.Failure<Guid>(RoomErrors.NameNotUnique);
            }

            var room = Room.Create(command.Name, command.Capacity, command.HourlyRate);

            context.Rooms.Add(room);

            await context.SaveChangesAsync(cancellationToken);

            return room.Id;
        }
    }

    public sealed class Endpoint : IEndpoint
    {
        public sealed record Request(string Name, int Capacity, decimal HourlyRate);

        public void MapEndpoint(IEndpointRouteBuilder app)
        {
            app.MapPost("rooms", async (
                Request request,
                ICommandHandler<Command, Guid> handler,
                CancellationToken cancellationToken) =>
            {
                var command = new Command(request.Name, request.Capacity, request.HourlyRate);

                Result<Guid> result = await handler.Handle(command, cancellationToken);

                return result.Match(Results.Ok, CustomResults.Problem);
            })
            .WithTags(Tags.Rooms);
        }
    }
}
