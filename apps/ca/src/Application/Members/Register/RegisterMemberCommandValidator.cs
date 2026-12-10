using FluentValidation;

namespace Application.Members.Register;

internal sealed class RegisterMemberCommandValidator : AbstractValidator<RegisterMemberCommand>
{
    public RegisterMemberCommandValidator()
    {
        RuleFor(c => c.Email).NotEmpty().EmailAddress().MaximumLength(200);
        RuleFor(c => c.Name).NotEmpty().MaximumLength(100);
    }
}
