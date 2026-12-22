using KeeperData.Core.DTOs;

namespace KeeperData.Core.Documents;

public static class DelegationDocumentExtensions
{
    private const string CphHolderRole = "holder";

    /// <summary>A response or withdrawal event stored atomically with the delegation state.</summary>
    public static DelegationAuditEntry AuditFor(this DelegationDocument invitation, UserAccountDocument actor, string action, string outcome, DateTime now) => new()
    {
        Date = now,
        Action = action,
        ActorAccountId = actor.Id,
        ActorName = actor.DisplayName ?? actor.Email,
        RecipientEmail = invitation.DelegateEmail,
        BusinessId = invitation.BusinessId,
        Role = invitation.Role,
        CphNumbers = [.. invitation.CphNumbers],
        Outcome = outcome
    };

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
    /// The delegation's holdings on which the person is a keeper administrator. On the rest they are a delegate.
    /// </summary>
    public static List<string> AdministeredCphNumbers(this DelegationDocument doc) =>
        doc.Role == DelegationRoles.KeeperAdministrator
            ? [.. doc.CphNumbers]
            : [.. doc.CphNumbers.Where(x => doc.KeeperAdministratorCphNumbers?.Contains(x) == true)];

    /// <summary>
    /// Each person's latest delegation. A new invitation replaces an expired one, so only the latest counts.
    /// </summary>
    public static List<DelegationDto> LatestPerPerson(this IEnumerable<DelegationDocument> docs, DateTime now) =>
        docs
            .GroupBy(x => x.DelegateEmail)
            .Select(x => x.MaxBy(d => d.CreatedDate)!.ToDto(now))
            .ToList();

    /// <summary>
    /// A CPH holder, with the holdings they hold for the business.
    /// </summary>
    public static PersonWithAccessDto ToPersonWithAccess(this UserAccountDocument account, IEnumerable<string> cphNumbers) => new()
    {
        Name = NameOf(account),
        Email = account.Email,
        Role = PersonWithAccessRoles.CphHolder,
        CphNumbers = cphNumbers.Order(StringComparer.Ordinal).ToList(),
        Status = DelegationStatuses.Active,
        LastSignInDate = account.AssociationsRefreshedDate
    };

    public static PersonWithAccessDto ToPersonWithAccess(this DelegationDto delegation) => new()
    {
        Name = delegation.DelegateName,
        Email = delegation.DelegateEmail,
        Role = delegation.Role,
        CphNumbers = delegation.CphNumbers,
        KeeperAdministratorCphNumbers = delegation.KeeperAdministratorCphNumbers,
        Status = delegation.Status,
        DelegationId = delegation.Id,
        InvitedBy = delegation.InvitedBy,
        InvitationSentDate = delegation.CreatedDate,
        InvitationExpiresDate = delegation.InvitationExpiresDate
    };

    private static string NameOf(UserAccountDocument account)
    {
        if (!string.IsNullOrWhiteSpace(account.DisplayName))
            return account.DisplayName;

        var name = string.Join(' ', new[] { account.FirstName, account.LastName }.Where(x => !string.IsNullOrWhiteSpace(x)));
        return name.Length > 0 ? name : account.Email;
    }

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
        KeeperAdministratorCphNumbers = doc.AdministeredCphNumbers(),
        Status = doc.Status,
        InvitedBy = doc.AuditTrail.Find(x => x.Action == DelegationAuditActions.InvitationCreated)?.ActorName,
        InvitationExpiresDate = doc.InvitationExpiresDate,
        CreatedDate = doc.CreatedDate
    };
}