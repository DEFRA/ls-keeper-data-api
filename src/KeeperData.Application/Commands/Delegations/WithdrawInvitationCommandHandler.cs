using KeeperData.Application.Services.Delegations;
using KeeperData.Core.Documents;
using KeeperData.Core.DTOs;
using KeeperData.Core.Exceptions;
using KeeperData.Core.Repositories;

namespace KeeperData.Application.Commands.Delegations;

public class WithdrawInvitationCommandHandler(
    DelegationManagementService management, IDelegationsRepository delegations, TimeProvider? timeProvider = null)
    : ICommandHandler<WithdrawInvitationCommand, DelegationDto>
{
    private readonly TimeProvider _clock = timeProvider ?? TimeProvider.System;

    public async Task<DelegationDto> Handle(WithdrawInvitationCommand request, CancellationToken cancellationToken)
    {
        var (invitation, actor) = await management.GetAsync(request.InvitationId, request.Subject, request.BusinessId, cancellationToken);
        if (invitation.Status == DelegationStatuses.Withdrawn)
            return invitation.ToDto();
        var now = _clock.GetUtcNow().UtcDateTime;
        if (invitation.Status != DelegationStatuses.Invited || invitation.InvitationExpiresDate <= now)
            throw new ConflictException("Only a pending, unexpired invitation can be withdrawn.");
        var audit = invitation.AuditFor(actor, DelegationAuditActions.InvitationWithdrawn, DelegationStatuses.Withdrawn, now);
        if (!await delegations.TryWithdrawAsync(invitation, audit, cancellationToken))
            throw new ConflictException("This invitation has changed. Reload it before continuing.");
        invitation.Status = DelegationStatuses.Withdrawn;
        invitation.LiveKey = null;
        return invitation.ToDto();
    }
}