using Application.Abstractions.Messaging;
using Application.Members.Register;
using SharedKernel;
using Web.Api.Extensions;
using Web.Api.Infrastructure;

namespace Web.Api.Endpoints.Members;

internal sealed class Register : IEndpoint
{
    public sealed record Request(string Email, string Name);

    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("members", async (
            Request request,
            ICommandHandler<RegisterMemberCommand, Guid> handler,
            CancellationToken cancellationToken) =>
        {
            var command = new RegisterMemberCommand(request.Email, request.Name);

            Result<Guid> result = await handler.Handle(command, cancellationToken);

            return result.Match(Results.Ok, CustomResults.Problem);
        })
        .WithTags(Tags.Members);
    }
}
