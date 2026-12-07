using KeeperData.Core.DTOs;

namespace KeeperData.Core.Documents;

public static class DelegationDocumentExtensions
{
    public static DelegationDto ToDto(this DelegationDocument doc) => new()
    {
        Id = doc.Id,
        BusinessId = doc.BusinessId,
        DelegateName = doc.DelegateName,
        DelegateEmail = doc.DelegateEmail,
        Role = doc.Role,
        CphNumbers = doc.CphNumbers,
        Status = doc.Status,
        InvitationExpiresDate = doc.InvitationExpiresDate,
        CreatedDate = doc.CreatedDate
    };
}