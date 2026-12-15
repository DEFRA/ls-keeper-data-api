using KeeperData.Core.DTOs;
using KeeperData.Core.Documents;
using KeeperData.Core.Exceptions;
using KeeperData.Core.Repositories;

namespace KeeperData.Application.Queries.Delegations;

public class GetInvitationQueryHandler(
    IDelegationsRepository delegations,
    InvitationDetailsService details)
    : IQueryHandler<GetInvitationQuery, InvitationDetailsDto>
{
    public async Task<InvitationDetailsDto> Handle(GetInvitationQuery request, CancellationToken cancellationToken)
    {
        var invitation = await delegations.GetByIdAsync(request.InvitationId, cancellationToken);
        // Do not reveal whether an invitation exists to a different recipient.
        if (invitation is null || !string.Equals(
            request.RecipientEmail.Trim(), invitation.DelegateEmail.Trim(), StringComparison.OrdinalIgnoreCase))
            throw new NotFoundException("Invitation is not available.");

        // A GET evaluates expiry without changing the stored invitation.
        return await details.GetAsync(invitation, cancellationToken);
    }
}