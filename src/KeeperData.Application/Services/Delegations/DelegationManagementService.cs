using KeeperData.Core.Documents;
using KeeperData.Core.Exceptions;
using KeeperData.Core.Repositories;

namespace KeeperData.Application.Services.Delegations;

/// <summary>Resolves the actor only from the independently verified identity subject.</summary>
public sealed class DelegationManagementService(IDelegationsRepository delegations, IUserAccountsRepository accounts, AppointmentService appointments)
{
    public async Task<(DelegationDocument Invitation, UserAccountDocument Actor)> GetAsync(
        string invitationId, string subject, string businessId, CancellationToken cancellationToken)
    {
        var actor = await accounts.FindBySubjectAsync(subject, cancellationToken);
        var administered = await appointments.HoldingsAdministeredAsync(actor, businessId, cancellationToken);
        if (administered.Count == 0)
            throw new ForbiddenException("You can only manage invitations for holdings you administer.");
        var invitation = await delegations.GetByIdAsync(invitationId, cancellationToken);
        if (invitation is null || invitation.BusinessId != businessId)
            throw new NotFoundException("Delegation is not available.");
        if (invitation.CphNumbers.Count == 0 || !invitation.CphNumbers.TrueForAll(administered.Contains))
            throw new ForbiddenException("You must administer every holding in the invitation.");
        return (invitation, actor!);
    }
}