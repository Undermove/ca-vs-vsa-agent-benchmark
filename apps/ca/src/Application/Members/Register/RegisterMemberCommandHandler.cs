using Application.Abstractions.Data;
using Application.Abstractions.Messaging;
using Domain.Members;
using Microsoft.EntityFrameworkCore;
using SharedKernel;

namespace Application.Members.Register;

internal sealed class RegisterMemberCommandHandler(IApplicationDbContext context)
    : ICommandHandler<RegisterMemberCommand, Guid>
{
    public async Task<Result<Guid>> Handle(RegisterMemberCommand command, CancellationToken cancellationToken)
    {
        string email = Member.NormalizeEmail(command.Email);

        if (await context.Members.AnyAsync(m => m.Email == email, cancellationToken))
        {
            return Result.Failure<Guid>(MemberErrors.EmailNotUnique);
        }

        var member = Member.Create(command.Email, command.Name);

        context.Members.Add(member);

        await context.SaveChangesAsync(cancellationToken);

        return member.Id;
    }
}
