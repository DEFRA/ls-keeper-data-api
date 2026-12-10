using KeeperData.Core.DTOs;
using KeeperData.Core.Documents;
using KeeperData.Core.Exceptions;
using KeeperData.Core.Repositories;

namespace KeeperData.Application.Queries.Delegations;

public class GetInvitationQueryHandler(
    IDelegationsRepository delegations,
    IHoldingDetailRepository holdings)
    : IQueryHandler<GetInvitationQuery, InvitationDetailsDto>
{
    public async Task<InvitationDetailsDto> Handle(GetInvitationQuery request, CancellationToken cancellationToken)
    {
        var invitation = await delegations.GetByIdAsync(request.InvitationId, cancellationToken);
        // Do not reveal whether an invitation exists to a different recipient.
        if (invitation is null || !string.Equals(
            request.RecipientEmail.Trim(), invitation.DelegateEmail.Trim(), StringComparison.OrdinalIgnoreCase))
            throw new NotFoundException("Invitation is not available.");

        string? businessName = null;
        var rows = new List<InvitationHoldingDto>();
        foreach (var cph in invitation.CphNumbers)
        {
            var holding = await holdings.GetHoldingDetailByCphAsync(cph, cancellationToken);
            businessName ??= holding?.Associations
                .FirstOrDefault(x => x.CustomerNumber == invitation.BusinessId)?.Name;
            rows.Add(new InvitationHoldingDto(cph, holding?.Name));
        }

        // Expiry is evaluated at read time; a GET never changes status or grants access.
        return new InvitationDetailsDto(invitation.ToDto(DateTime.UtcNow), businessName, rows);
    }
}