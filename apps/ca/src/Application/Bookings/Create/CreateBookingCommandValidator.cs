using Domain.Bookings;
using FluentValidation;

namespace Application.Bookings.Create;

internal sealed class CreateBookingCommandValidator : AbstractValidator<CreateBookingCommand>
{
    public CreateBookingCommandValidator()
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
