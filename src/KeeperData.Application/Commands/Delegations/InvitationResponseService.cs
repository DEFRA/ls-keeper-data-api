using KeeperData.Application.Services.Delegations;
using KeeperData.Core.Documents;
using KeeperData.Core.DTOs;
using KeeperData.Core.Exceptions;
using KeeperData.Core.Repositories;

namespace KeeperData.Application.Commands.Delegations;

public enum InvitationDecision { Accept, Decline }

/// <summary>Checks recipient and invitation state once for both response journeys.</summary>
public sealed class InvitationResponseService(
    IDelegationsRepository delegations,
    IUserAccountsRepository accounts,
    AppointmentService appointments,
    TimeProvider? timeProvider = null)
{
    private readonly TimeProvider _clock = timeProvider ?? TimeProvider.System;

    public async Task<DelegationDto> RespondAsync(IInvitationResponseCommand request, InvitationDecision decision, CancellationToken cancellationToken)
    {
        var (status, action) = decision switch
        {
            InvitationDecision.Accept => (DelegationStatuses.Active, DelegationAuditActions.InvitationAccepted),
            InvitationDecision.Decline => (DelegationStatuses.Declined, DelegationAuditActions.InvitationDeclined),
            _ => throw new ArgumentOutOfRangeException(nameof(decision))
        };
        var invitation = await delegations.GetByIdAsync(request.InvitationId, cancellationToken);
        if (invitation is null || !MatchesEmail(invitation.DelegateEmail, request.RecipientEmail))
            throw new NotFoundException("Invitation is not available.");
        var account = await accounts.FindBySubjectAsync(request.Subject, cancellationToken);
        if (account is null || account.Deleted || !MatchesEmail(account.Email, request.RecipientEmail))
            throw new NotFoundException("Invitation is not available.");
        if (invitation.Status == status && invitation.DelegateAccountId == account.Id)
            return invitation.ToDto(); // Retry of this recipient's successful decision, with no second audit.
        EnsurePending(invitation, _clock.GetUtcNow().UtcDateTime);
        if (decision == InvitationDecision.Accept)
            await EnsureOfferedAccessAsync(invitation, cancellationToken);

        // Authority lookup can take time: recheck expiry immediately before writing.
        var now = _clock.GetUtcNow().UtcDateTime;
        EnsurePending(invitation, now);
        var audit = new DelegationAuditEntry
        {
            Date = now,
            Action = action,
            ActorAccountId = account.Id,
            ActorName = account.DisplayName ?? account.Email,
            RecipientEmail = invitation.DelegateEmail,
            BusinessId = invitation.BusinessId,
            Role = invitation.Role,
            CphNumbers = [.. invitation.CphNumbers],
            Outcome = status
        };
        if (!await delegations.TryRespondAsync(invitation, account.Id, status, audit, cancellationToken))
            throw new ConflictException("This invitation has already changed. Reload it before continuing.");
        invitation.Status = status;
        invitation.DelegateAccountId = account.Id;
        return invitation.ToDto();
    }

    private static bool MatchesEmail(string stored, string recipient) =>
        string.Equals(stored.Trim(), recipient.Trim(), StringComparison.OrdinalIgnoreCase);

    private static void EnsurePending(DelegationDocument invitation, DateTime now)
    {
        if (invitation.Status != DelegationStatuses.Invited || invitation.InvitationExpiresDate <= now)
            throw new ConflictException("This invitation is no longer available to respond to.");
    }

    private async Task EnsureOfferedAccessAsync(DelegationDocument invitation, CancellationToken cancellationToken)
    {
        // The inviter must still administer every holding offered, as its CPH holder or a keeper administrator.
        var inviter = await accounts.GetByIdAsync(invitation.DelegatorAccountId, cancellationToken);
        var administered = await appointments.HoldingsAdministeredAsync(inviter, invitation.BusinessId, cancellationToken);
        if (!DelegationRoles.Appointable.Contains(invitation.Role) || invitation.CphNumbers.Count == 0 || !invitation.CphNumbers.TrueForAll(administered.Contains))
            throw new ConflictException("The offered access is no longer available.");
    }
}