using KeeperData.Core.Documents;
using KeeperData.Core.DTOs;
using KeeperData.Core.Repositories;

namespace KeeperData.Application.Queries.Delegations;

/// <summary>Request-scoped metadata lookups shared by invitation and active-delegation views.</summary>
public sealed class InvitationDetailsService(IHoldingDetailRepository holdings)
{
    private readonly Dictionary<string, HoldingDetail?> _holdings = new(StringComparer.OrdinalIgnoreCase);

    public async Task<InvitationDetailsDto> GetAsync(DelegationDocument invitation, CancellationToken cancellationToken)
    {
        string? businessName = null;
        var rows = new List<InvitationHoldingDto>(invitation.CphNumbers.Count);
        foreach (var cph in invitation.CphNumbers)
        {
            if (!_holdings.TryGetValue(cph, out var holding))
            {
                holding = await holdings.GetHoldingDetailByCphAsync(cph, cancellationToken);
                _holdings[cph] = holding;
            }
            businessName ??= holding?.Associations.FirstOrDefault(x => x.CustomerNumber == invitation.BusinessId)?.Name;
            rows.Add(new InvitationHoldingDto(cph, holding?.Name));
        }
        var dto = invitation.ToDto(DateTime.UtcNow);
        dto.BusinessName = businessName;
        dto.Holdings = rows;
        return new InvitationDetailsDto(dto, businessName, rows);
    }
}