using KeeperData.Core.Documents;
using KeeperData.Core.DTOs;
using KeeperData.Core.Exceptions;
using KeeperData.Core.Repositories;
using MongoDB.Driver;

namespace KeeperData.Application.Commands.Delegations;

public class CreateDelegationCommandHandler(
    IDelegationsRepository delegations,
    IUserAccountsRepository userAccounts)
    : ICommandHandler<CreateDelegationCommand, DelegationDto>
{
    public const int InvitationDays = 7; // LKPR-430

    private const string CphHolderRole = "holder";
    private const string AlreadyLive = "This person already has access to the business, or an invitation waiting.";

    public async Task<DelegationDto> Handle(CreateDelegationCommand request, CancellationToken cancellationToken)
    {
        var delegator = await userAccounts.GetByIdAsync(request.DelegatorAccountId, cancellationToken);

        var cphNumbers = request.CphNumbers.Distinct().ToList();
        EnsureCanDelegate(delegator, request.BusinessId, cphNumbers);

        if (string.Equals(delegator.Email, request.DelegateEmail, StringComparison.OrdinalIgnoreCase))
            throw new DomainException("You cannot appoint yourself.");

        var now = DateTime.UtcNow;
        await ClearExpiredInvitationAsync(request, now, cancellationToken);

        var delegation = BuildInvitation(request, delegator, cphNumbers, now);

        try
        {
            await delegations.AddAsync(delegation, cancellationToken);
        }
        catch (MongoWriteException ex) when (ex.WriteError?.Category == ServerErrorCategory.DuplicateKey)
        {
            throw new ConflictException(AlreadyLive, ex);
        }

        return delegation.ToDto();
    }

    /// <summary>
    /// The caller only tells us who is acting, so their right to delegate is checked here: they must be
    /// the CPH holder, for this business, of every holding. Owner associations do not count.
    /// </summary>
    private static void EnsureCanDelegate(UserAccountDocument? delegator, string businessId, List<string> cphNumbers)
    {
        HashSet<string> held = delegator is null || delegator.Deleted
            ? []
            : delegator.CphAssociations
                .Where(a => string.Equals(a.Role, CphHolderRole, StringComparison.OrdinalIgnoreCase) && a.PartyId == businessId)
                .Select(a => a.CphNumber)
                .ToHashSet();

        if (!cphNumbers.TrueForAll(held.Contains))
            throw new ForbiddenException("You can only give access to holdings you are the CPH holder for.");
    }

    private async Task ClearExpiredInvitationAsync(CreateDelegationCommand request, DateTime now, CancellationToken cancellationToken)
    {
        var existing = await delegations.FindLiveAsync(request.BusinessId, request.DelegateEmail, cancellationToken);

        if (existing is null)
            return;

        if (existing.Status != DelegationStatuses.Invited || existing.InvitationExpiresDate > now)
            throw new ConflictException(AlreadyLive);

        existing.Status = DelegationStatuses.Expired;
        existing.LiveKey = null;
        existing.LastUpdatedDate = now;
        existing.AuditTrail.Add(Audit(existing, DelegationAuditActions.InvitationExpired, null, "System", existing.InvitationExpiresDate));

        await delegations.UpdateAsync(existing, cancellationToken);
    }

    private static DelegationDocument BuildInvitation(
        CreateDelegationCommand request,
        UserAccountDocument delegator,
        List<string> cphNumbers,
        DateTime now)
    {
        var delegation = new DelegationDocument
        {
            Id = Guid.NewGuid().ToString(),
            BusinessId = request.BusinessId,
            DelegatorAccountId = delegator.Id,
            DelegateName = request.DelegateName,
            DelegateEmail = request.DelegateEmail.ToLowerInvariant(),
            Role = DelegationRoles.Delegate,
            CphNumbers = cphNumbers,
            Status = DelegationStatuses.Invited,
            LiveKey = DelegationDocument.BuildLiveKey(request.BusinessId, request.DelegateEmail),
            InvitationExpiresDate = now.AddDays(InvitationDays),
            CreatedDate = now,
            LastUpdatedDate = now
        };

        delegation.AuditTrail.Add(Audit(
            delegation,
            DelegationAuditActions.InvitationCreated,
            delegator.Id,
            delegator.DisplayName ?? delegator.Email,
            now));

        return delegation;
    }

    private static DelegationAuditEntry Audit(DelegationDocument delegation, string action, string? actorId, string actorName, DateTime date) => new()
    {
        Date = date,
        Action = action,
        ActorAccountId = actorId,
        ActorName = actorName,
        RecipientEmail = delegation.DelegateEmail,
        BusinessId = delegation.BusinessId,
        Role = delegation.Role,
        CphNumbers = [.. delegation.CphNumbers],
        Outcome = delegation.Status
    };
}