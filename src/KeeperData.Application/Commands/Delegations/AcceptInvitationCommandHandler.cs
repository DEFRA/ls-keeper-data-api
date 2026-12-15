using KeeperData.Core.DTOs;

namespace KeeperData.Application.Commands.Delegations;

public class AcceptInvitationCommandHandler(InvitationResponseService responses)
    : ICommandHandler<AcceptInvitationCommand, DelegationDto>
{
    public Task<DelegationDto> Handle(AcceptInvitationCommand request, CancellationToken cancellationToken) =>
        responses.RespondAsync(request, InvitationDecision.Accept, cancellationToken);
}