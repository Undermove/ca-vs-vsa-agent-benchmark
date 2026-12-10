using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Web.Api.Common;
using Web.Api.Common.Endpoints;
using Web.Api.Common.Extensions;
using Web.Api.Common.Messaging;
using Web.Api.Database;
using Web.Api.Features.Members;
using Web.Api.Features.Rooms;

namespace Web.Api.Features.Bookings;

public static class CreateBooking
{
    public sealed record Command(
        Guid RoomId,
        Guid MemberId,
        DateTime Start,
        DateTime End,
        int Attendees) : ICommand<Guid>;

    public sealed class Validator : AbstractValidator<Command>
    {
        public Validator()
        {
            RuleFor(c => c.RoomId).NotEmpty();
            RuleFor(c => c.MemberId).NotEmpty();
            RuleFor(c => c.Attendees).GreaterThanOrEqualTo(1);

            RuleFor(c => c.Start)
                .LessThan(c => c.End)
                .Must(BookingPolicy.IsAlignedToSlot)
                .WithMessage("The start must fall on a 30-minute boundary.");

            RuleFor(c => c.End)
                .Must(BookingPolicy.IsAlignedToSlot)
                .WithMessage("The end must fall on a 30-minute boundary.");

            RuleFor(c => c.End - c.Start)
                .InclusiveBetween(BookingPolicy.MinDuration, BookingPolicy.MaxDuration)
                .WithName("Duration")
                .When(c => c.Start < c.End);

            RuleFor(c => c)
                .Must(c => BookingPolicy.IsWithinOpeningHours(c.Start, c.End))
                .WithName("OpeningHours")
                .WithMessage("The booking must be within opening hours (08:00-20:00 UTC).")
                .When(c => c.Start < c.End);
        }
    }

    internal sealed class Handler(ApplicationDbContext context, TimeProvider timeProvider)
        : ICommandHandler<Command, Guid>
    {
        public async Task<Result<Guid>> Handle(Command command, CancellationToken cancellationToken)
        {
            Room? room = await context.Rooms
                .AsNoTracking()
                .SingleOrDefaultAsync(r => r.Id == command.RoomId, cancellationToken);

            if (room is null)
            {
                return Result.Failure<Guid>(RoomErrors.NotFound(command.RoomId));
            }

            if (!await context.Members.AnyAsync(m => m.Id == command.MemberId, cancellationToken))
            {
                return Result.Failure<Guid>(MemberErrors.NotFound(command.MemberId));
            }

            Result<Booking> result = Booking.Reserve(
                room,
                command.MemberId,
                command.Start,
                command.End,
                command.Attendees,
                timeProvider.GetUtcNow().UtcDateTime);

            if (result.IsFailure)
            {
                return Result.Failure<Guid>(result.Error);
            }

            bool overlaps = await context.Bookings
                .AnyAsync(
                    b => b.RoomId == command.RoomId &&
                         b.Status == BookingStatus.Confirmed &&
                         b.Start <= command.End &&
                         b.End >= command.Start,
                    cancellationToken);

            if (overlaps)
            {
                return Result.Failure<Guid>(BookingErrors.Overlap);
            }

            context.Bookings.Add(result.Value);

            await context.SaveChangesAsync(cancellationToken);

            return result.Value.Id;
        }
    }

    public sealed class Endpoint : IEndpoint
    {
        public sealed record Request(Guid RoomId, Guid MemberId, DateTime Start, DateTime End, int Attendees);

        public void MapEndpoint(IEndpointRouteBuilder app)
        {
            app.MapPost("bookings", async (
                Request request,
                ICommandHandler<Command, Guid> handler,
                CancellationToken cancellationToken) =>
            {
                var command = new Command(
                    request.RoomId,
                    request.MemberId,
                    request.Start,
                    request.End,
                    request.Attendees);

                Result<Guid> result = await handler.Handle(command, cancellationToken);

                return result.Match(Results.Ok, CustomResults.Problem);
            })
            .WithTags(Tags.Bookings);
        }
    }
}
