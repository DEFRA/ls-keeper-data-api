using KeeperData.Core.DTOs;

namespace KeeperData.Application.Commands.Delegations;

public class DeclineInvitationCommandHandler(InvitationResponseService responses)
    : ICommandHandler<DeclineInvitationCommand, DelegationDto>
{
    public Task<DelegationDto> Handle(DeclineInvitationCommand request, CancellationToken cancellationToken) =>
        responses.RespondAsync(request, InvitationDecision.Decline, cancellationToken);
}