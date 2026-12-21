using FluentValidation;
using KeeperData.Application.Services.Delegations;
using KeeperData.Core.Documents;
using KeeperData.Core.DTOs;
using KeeperData.Core.Exceptions;
using KeeperData.Core.Repositories;

namespace KeeperData.Application.Commands.Delegations;

/// <summary>
/// Promotes a delegate to keeper administrator on some of their holdings (LKPR-433, US-KA-07). Their role on
/// their other holdings does not change.
/// </summary>
public record ChangeDelegationRoleCommand(
    string DelegationId,
    string ActorAccountId,
    IReadOnlyList<string> CphNumbers,
    string Role) : ICommand<DelegationDto>;

public class ChangeDelegationRoleCommandValidator : AbstractValidator<ChangeDelegationRoleCommand>
{
    public ChangeDelegationRoleCommandValidator()
    {
        RuleFor(x => x.DelegationId).NotEmpty().MaximumLength(256);
        RuleFor(x => x.ActorAccountId).NotEmpty().MaximumLength(256);
        // Changing a keeper administrator to a delegate is a separate story (LKPR-438).
        RuleFor(x => x.Role).Equal(DelegationRoles.KeeperAdministrator)
            .WithMessage("Role must be keeper-administrator.");
        RuleFor(x => x.CphNumbers).NotEmpty();
        RuleForEach(x => x.CphNumbers).NotEmpty().Matches(CreateDelegationCommandValidator.CphNumberRegex());
    }
}

public class ChangeDelegationRoleCommandHandler(
    IDelegationsRepository delegations,
    IUserAccountsRepository userAccounts,
    AppointmentService appointments,
    TimeProvider? timeProvider = null)
    : ICommandHandler<ChangeDelegationRoleCommand, DelegationDto>
{
    private const string Changed = "This person's access has changed. Reload it before continuing.";

    private readonly TimeProvider _clock = timeProvider ?? TimeProvider.System;

    public async Task<DelegationDto> Handle(ChangeDelegationRoleCommand request, CancellationToken cancellationToken)
    {
        var delegation = await delegations.GetByIdAsync(request.DelegationId, cancellationToken)
            ?? throw new NotFoundException("Delegation is not available.");
        var actor = await GetActorAsync(request, delegation, cancellationToken);

        if (delegation.DelegateAccountId == actor.Id ||
            string.Equals(delegation.DelegateEmail, actor.Email, StringComparison.OrdinalIgnoreCase))
            throw new DomainException("You cannot change your own role.");

        if (delegation.Status != DelegationStatuses.Active || !request.CphNumbers.All(delegation.CphNumbers.Contains))
            throw new ConflictException(Changed);

        var administered = delegation.AdministeredCphNumbers();
        var promoted = request.CphNumbers.Distinct().Except(administered).ToList();

        if (promoted.Count == 0)
            return delegation.ToDto(); // A retry of a promotion already made, with no second audit entry.

        administered.AddRange(promoted);

        // Once they administer every holding, their role says so on its own.
        var everywhere = delegation.CphNumbers.TrueForAll(administered.Contains);
        var role = everywhere ? DelegationRoles.KeeperAdministrator : delegation.Role;
        var some = everywhere ? null : administered;

        var audit = new DelegationAuditEntry
        {
            Date = _clock.GetUtcNow().UtcDateTime,
            Action = DelegationAuditActions.PromotedToKeeperAdministrator,
            ActorAccountId = actor.Id,
            ActorName = actor.DisplayName ?? actor.Email,
            RecipientEmail = delegation.DelegateEmail,
            BusinessId = delegation.BusinessId,
            Role = DelegationRoles.KeeperAdministrator,
            CphNumbers = promoted,
            Outcome = delegation.Status
        };

        if (!await delegations.TryChangeRolesAsync(delegation, role, some, audit, cancellationToken))
            throw new ConflictException(Changed);

        delegation.Role = role;
        delegation.KeeperAdministratorCphNumbers = some;

        return delegation.ToDto();
    }

    /// <summary>
    /// The caller only tells us who is acting, so their right to promote is checked here: they must
    /// administer every holding, as its CPH holder or a keeper administrator for it.
    /// </summary>
    private async Task<UserAccountDocument> GetActorAsync(
        ChangeDelegationRoleCommand request,
        DelegationDocument delegation,
        CancellationToken cancellationToken)
    {
        var actor = await userAccounts.GetByIdAsync(request.ActorAccountId, cancellationToken);
        var administered = await appointments.HoldingsAdministeredAsync(actor, delegation.BusinessId, cancellationToken);

        if (actor is null || request.CphNumbers.Count == 0 || !request.CphNumbers.All(administered.Contains))
            throw new ForbiddenException("You can only change roles on holdings you administer.");

        return actor;
    }
}