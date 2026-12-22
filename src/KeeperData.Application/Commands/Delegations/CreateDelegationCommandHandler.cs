using KeeperData.Application.Services.Delegations;
using KeeperData.Core.Documents;
using KeeperData.Core.DTOs;
using KeeperData.Core.Exceptions;
using KeeperData.Core.Repositories;
using MongoDB.Driver;

namespace KeeperData.Application.Commands.Delegations;

public class CreateDelegationCommandHandler(
    IDelegationsRepository delegations,
    IUserAccountsRepository userAccounts,
    AppointmentService appointments)
    : ICommandHandler<CreateDelegationCommand, DelegationDto>
{
    public const int InvitationDays = 7; // LKPR-430

    private const string AlreadyLive = "This person already has access to the business, or an invitation waiting.";

    public async Task<DelegationDto> Handle(CreateDelegationCommand request, CancellationToken cancellationToken)
    {
        var cphNumbers = request.CphNumbers.Distinct().ToList();
        var delegator = await GetDelegatorAsync(request, cphNumbers, cancellationToken);

        var appointment = new Appointment(request.BusinessId, request.DelegateName, request.DelegateEmail, request.Role, cphNumbers);

        if (string.Equals(delegator.Email, request.DelegateEmail, StringComparison.OrdinalIgnoreCase))
        {
            await appointments.RecordRejectionAsync(delegator, appointment, AppointmentRejectionReasons.Self, cancellationToken);
            throw new DomainException("You cannot appoint yourself.");
        }

        var now = DateTime.UtcNow;
        if (!await TryClearExpiredInvitationAsync(request, now, cancellationToken))
            await RejectAsExistingAsync(delegator, appointment, null, cancellationToken);

        var delegation = BuildInvitation(request, delegator, cphNumbers, now);

        try
        {
            await delegations.AddAsync(delegation, cancellationToken);
        }
        catch (MongoWriteException ex) when (ex.WriteError?.Category == ServerErrorCategory.DuplicateKey)
        {
            await RejectAsExistingAsync(delegator, appointment, ex, cancellationToken);
        }

        return delegation.ToDto();
    }

    /// <summary>
    /// The caller only tells us who is acting, so their right to delegate is checked here: they must
    /// administer, for this business, every holding, as its CPH holder or a keeper administrator for it.
    /// Owner associations do not count, and delegates administer nothing.
    /// </summary>
    private async Task<UserAccountDocument> GetDelegatorAsync(
        CreateDelegationCommand request,
        List<string> cphNumbers,
        CancellationToken cancellationToken)
    {
        var delegator = await userAccounts.GetByIdAsync(request.DelegatorAccountId, cancellationToken);
        var administered = await appointments.HoldingsAdministeredAsync(delegator, request.BusinessId, cancellationToken);

        if (delegator is null || cphNumbers.Count == 0 || !cphNumbers.TrueForAll(administered.Contains))
            throw new ForbiddenException("You can only give access to holdings you administer.");

        return delegator;
    }

    private async Task RejectAsExistingAsync(
        UserAccountDocument delegator,
        Appointment appointment,
        Exception? cause,
        CancellationToken cancellationToken)
    {
        await appointments.RecordRejectionAsync(delegator, appointment, AppointmentRejectionReasons.Existing, cancellationToken);
        throw cause is null ? new ConflictException(AlreadyLive) : new ConflictException(AlreadyLive, cause);
    }

    /// <summary>
    /// Closes the person's invitation if it lapsed. False if they already have access or an invitation
    /// waiting.
    /// </summary>
    private async Task<bool> TryClearExpiredInvitationAsync(CreateDelegationCommand request, DateTime now, CancellationToken cancellationToken)
    {
        var existing = await delegations.FindLiveAsync(request.BusinessId, request.DelegateEmail, cancellationToken);

        if (existing is null)
            return true;

        if (existing.Status != DelegationStatuses.Invited || existing.InvitationExpiresDate > now)
            return false;

        existing.Status = DelegationStatuses.Expired;
        existing.LiveKey = null;
        existing.LastUpdatedDate = now;
        existing.AuditTrail.Add(Audit(existing, DelegationAuditActions.InvitationExpired, null, "System", existing.InvitationExpiresDate));

        return await delegations.TryExpireAsync(existing, now, cancellationToken);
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
            Role = request.Role,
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