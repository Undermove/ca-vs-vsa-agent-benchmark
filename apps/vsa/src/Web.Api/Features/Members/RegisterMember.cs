using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Web.Api.Common;
using Web.Api.Common.Endpoints;
using Web.Api.Common.Extensions;
using Web.Api.Common.Messaging;
using Web.Api.Database;

namespace Web.Api.Features.Members;

public static class RegisterMember
{
    public sealed record Command(string Email, string Name) : ICommand<Guid>;

    public sealed class Validator : AbstractValidator<Command>
    {
        public Validator()
        {
            RuleFor(c => c.Email).NotEmpty().EmailAddress().MaximumLength(200);
            RuleFor(c => c.Name).NotEmpty().MaximumLength(100);
        }
    }

    internal sealed class Handler(ApplicationDbContext context) : ICommandHandler<Command, Guid>
    {
        public async Task<Result<Guid>> Handle(Command command, CancellationToken cancellationToken)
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

    public sealed class Endpoint : IEndpoint
    {
        public sealed record Request(string Email, string Name);

        public void MapEndpoint(IEndpointRouteBuilder app)
        {
            app.MapPost("members", async (
                Request request,
                ICommandHandler<Command, Guid> handler,
                CancellationToken cancellationToken) =>
            {
                var command = new Command(request.Email, request.Name);

                Result<Guid> result = await handler.Handle(command, cancellationToken);

                return result.Match(Results.Ok, CustomResults.Problem);
            })
            .WithTags(Tags.Members);
        }
    }
}
