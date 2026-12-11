using KeeperData.Core.DTOs;

namespace KeeperData.Core.Documents;

public static class DelegationDocumentExtensions
{
    private const string CphHolderRole = "holder";

    /// <summary>
    /// The holdings the account is the CPH holder of for a business. Owner associations do not count.
    /// </summary>
    public static HashSet<string> CphNumbersHeldFor(this UserAccountDocument? account, string businessId) =>
        account is null || account.Deleted
            ? []
            : account.CphAssociations
                .Where(a => string.Equals(a.Role, CphHolderRole, StringComparison.OrdinalIgnoreCase) && a.PartyId == businessId)
                .Select(a => a.CphNumber)
                .ToHashSet();

    /// <summary>
    /// As ToDto, but an invitation which has lapsed and not been marked yet shows as expired.
    /// </summary>
    public static DelegationDto ToDto(this DelegationDocument doc, DateTime now)
    {
        var dto = doc.ToDto();

        if (doc.Status == DelegationStatuses.Invited && doc.InvitationExpiresDate <= now)
            dto.Status = DelegationStatuses.Expired;

        return dto;
    }

    public static DelegationDto ToDto(this DelegationDocument doc) => new()
    {
        Id = doc.Id,
        BusinessId = doc.BusinessId,
        DelegateName = doc.DelegateName,
        DelegateEmail = doc.DelegateEmail,
        Role = doc.Role,
        CphNumbers = doc.CphNumbers,
        Status = doc.Status,
        InvitedBy = doc.AuditTrail.Find(x => x.Action == DelegationAuditActions.InvitationCreated)?.ActorName,
        InvitationExpiresDate = doc.InvitationExpiresDate,
        CreatedDate = doc.CreatedDate
    };
}