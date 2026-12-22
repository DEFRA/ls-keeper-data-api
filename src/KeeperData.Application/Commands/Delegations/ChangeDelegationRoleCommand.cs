using FluentValidation;
using KeeperData.Application.Services.Delegations;
using KeeperData.Core.Documents;
using KeeperData.Core.DTOs;
using KeeperData.Core.Exceptions;
using KeeperData.Core.Repositories;

namespace KeeperData.Application.Commands.Delegations;

/// <summary>
/// Promotes a delegate to keeper administrator on some of their holdings (LKPR-433, US-KA-07), or changes a
/// keeper administrator back to a delegate on one (LKPR-438). Their role on their other holdings does not
/// change.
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
        RuleFor(x => x.Role).Must(x => x is DelegationRoles.KeeperAdministrator or DelegationRoles.Delegate)
            .WithMessage("Role must be keeper-administrator or delegate.");
        RuleFor(x => x.CphNumbers).NotEmpty();
        // Each holding is a separate change when taking the role away (LKPR-438).
        RuleFor(x => x.CphNumbers).Must(x => x.Count <= 1)
            .When(x => x.Role == DelegationRoles.Delegate && x.CphNumbers is not null)
            .WithMessage("Change a keeper administrator to a delegate on one holding at a time.");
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
        var promoting = request.Role == DelegationRoles.KeeperAdministrator;
        var changed = request.CphNumbers.Distinct().Where(x => administered.Contains(x) != promoting).ToList();

        if (changed.Count == 0)
            return delegation.ToDto(); // A retry of a change already made, with no second audit entry.

        administered = promoting ? [.. administered, .. changed] : [.. administered.Except(changed)];

        // The list is only needed when they administer some holdings and not others.
        var everywhere = delegation.CphNumbers.TrueForAll(administered.Contains);
        var role = everywhere ? DelegationRoles.KeeperAdministrator : DelegationRoles.Delegate;
        var some = everywhere || administered.Count == 0 ? null : administered;

        var audit = new DelegationAuditEntry
        {
            Date = _clock.GetUtcNow().UtcDateTime,
            Action = promoting ? DelegationAuditActions.PromotedToKeeperAdministrator : DelegationAuditActions.DemotedToDelegate,
            ActorAccountId = actor.Id,
            ActorName = actor.DisplayName ?? actor.Email,
            RecipientEmail = delegation.DelegateEmail,
            BusinessId = delegation.BusinessId,
            Role = request.Role,
            CphNumbers = changed,
            Outcome = delegation.Status
        };

        if (!await delegations.TryChangeRolesAsync(delegation, role, some, audit, cancellationToken))
            throw new ConflictException(Changed);

        delegation.Role = role;
        delegation.KeeperAdministratorCphNumbers = some;

        return delegation.ToDto();
    }

    /// <summary>
    /// The caller only tells us who is acting, so their right to change roles is checked here: they must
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