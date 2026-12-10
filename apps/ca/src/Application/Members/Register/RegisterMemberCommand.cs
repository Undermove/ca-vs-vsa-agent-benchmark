using Application.Abstractions.Messaging;

namespace Application.Members.Register;

public sealed record RegisterMemberCommand(string Email, string Name) : ICommand<Guid>;
