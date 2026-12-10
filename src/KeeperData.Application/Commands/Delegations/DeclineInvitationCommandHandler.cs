using KeeperData.Core.Documents;
using KeeperData.Core.DTOs;
using KeeperData.Core.Exceptions;
using KeeperData.Core.Repositories;

namespace KeeperData.Application.Commands.Delegations;

public class DeclineInvitationCommandHandler(IDelegationsRepository delegations, IUserAccountsRepository accounts)
    : ICommandHandler<DeclineInvitationCommand, DelegationDto>
{
    public async Task<DelegationDto> Handle(DeclineInvitationCommand request, CancellationToken cancellationToken)
    {
        var invitation = await delegations.GetByIdAsync(request.InvitationId, cancellationToken);
        if (invitation is null || !string.Equals(invitation.DelegateEmail, request.RecipientEmail.Trim(), StringComparison.OrdinalIgnoreCase))
            throw new NotFoundException("Invitation is not available.");
        var account = await accounts.FindBySubjectAsync(request.Subject, cancellationToken);
        if (account is null || account.Deleted || !string.Equals(account.Email, request.RecipientEmail.Trim(), StringComparison.OrdinalIgnoreCase))
            throw new NotFoundException("Invitation is not available.");
        if (invitation.Status == DelegationStatuses.Declined && invitation.DelegateAccountId == account.Id)
            return invitation.ToDto(); // Retried successful request, without a second audit event.
        var now = DateTime.UtcNow;
        if (invitation.Status != DelegationStatuses.Invited || invitation.InvitationExpiresDate <= now)
            throw new ConflictException("This invitation is no longer available to decline.");
        var audit = new DelegationAuditEntry
        {
            Date = now,
            Action = DelegationAuditActions.InvitationDeclined,
            ActorAccountId = account.Id,
            ActorName = account.DisplayName ?? account.Email,
            RecipientEmail = invitation.DelegateEmail,
            BusinessId = invitation.BusinessId,
            Role = invitation.Role,
            CphNumbers = [.. invitation.CphNumbers],
            Outcome = DelegationStatuses.Declined
        };
        if (!await delegations.TryRespondAsync(invitation, account.Id, DelegationStatuses.Declined, audit, cancellationToken))
            throw new ConflictException("This invitation has already changed. Reload it before continuing.");
        invitation.Status = DelegationStatuses.Declined;
        invitation.DelegateAccountId = account.Id;
        return invitation.ToDto();
    }
}