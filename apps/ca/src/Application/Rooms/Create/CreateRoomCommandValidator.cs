using FluentValidation;

namespace Application.Rooms.Create;

internal sealed class CreateRoomCommandValidator : AbstractValidator<CreateRoomCommand>
{
    public CreateRoomCommandValidator()
    {
        RuleFor(c => c.Name).NotEmpty().MaximumLength(100);
        RuleFor(c => c.Capacity).InclusiveBetween(1, 50);
        RuleFor(c => c.HourlyRate).GreaterThan(0).LessThanOrEqualTo(1000);
    }
}
