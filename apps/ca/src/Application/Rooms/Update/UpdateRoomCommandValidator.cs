using FluentValidation;

namespace Application.Rooms.Update;

internal sealed class UpdateRoomCommandValidator : AbstractValidator<UpdateRoomCommand>
{
    public UpdateRoomCommandValidator()
    {
        RuleFor(c => c.RoomId).NotEmpty();
        RuleFor(c => c.Name).NotEmpty().MaximumLength(100);
        RuleFor(c => c.Capacity).InclusiveBetween(1, 50);
        RuleFor(c => c.HourlyRate).GreaterThan(0).LessThanOrEqualTo(1000);
    }
}
