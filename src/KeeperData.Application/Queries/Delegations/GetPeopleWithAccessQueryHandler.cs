using KeeperData.Application.Services.Delegations;
using KeeperData.Core.Documents;
using KeeperData.Core.DTOs;
using KeeperData.Core.Exceptions;
using KeeperData.Core.Repositories;

namespace KeeperData.Application.Queries.Delegations;

public class GetPeopleWithAccessQueryHandler(
    IDelegationsRepository delegations,
    IUserAccountsRepository userAccounts,
    AppointmentService appointments)
    : IQueryHandler<GetPeopleWithAccessQuery, List<PersonWithAccessDto>>
{
    // Roles in the order people are listed. Anything else goes last.
    private static readonly string[] RoleOrder = [PersonWithAccessRoles.CphHolder, DelegationRoles.KeeperAdministrator, DelegationRoles.Delegate];

    // Ended delegations, such as withdrawn or revoked ones, belong in the history rather than here.
    private static readonly string[] ListedStatuses =
        [DelegationStatuses.Active, DelegationStatuses.Invited, DelegationStatuses.Expired];

    public async Task<List<PersonWithAccessDto>> Handle(GetPeopleWithAccessQuery request, CancellationToken cancellationToken)
    {
        var businessId = request.BusinessId;

        // The caller only tells us who is asking, so their right to see the list is checked here.
        var account = await userAccounts.GetByIdAsync(request.AccountId, cancellationToken);

        if ((await appointments.HoldingsAdministeredAsync(account, businessId, cancellationToken)).Count == 0)
            throw new ForbiddenException("You can only see who has access to a business you administer.");

        // Only CPH holders who have signed in have an account, so only they are known here.
        var holders = (await userAccounts.FindAsync(
                x => !x.Deleted && x.CphAssociations.Any(a => a.PartyId == businessId), cancellationToken))
            .Select(x => (Account: x, CphNumbers: x.CphNumbersHeldFor(businessId)))
            .Where(x => x.CphNumbers.Count > 0)
            .Select(x => x.Account.ToPersonWithAccess(x.CphNumbers));

        var latest = (await delegations.FindAsync(x => x.BusinessId == businessId, cancellationToken))
            .LatestPerPerson(DateTime.UtcNow)
            .Where(x => ListedStatuses.Contains(x.Status));

        var delegates = await Task.WhenAll(latest.Select(x => WithLastSignInAsync(x, cancellationToken)));

        return holders
            .Concat(delegates)
            .OrderBy(x => RoleRank(x.Role))
            .ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    // Only someone whose access is active can have signed in to use it.
    private async Task<PersonWithAccessDto> WithLastSignInAsync(DelegationDto delegation, CancellationToken cancellationToken)
    {
        var person = delegation.ToPersonWithAccess();

        if (delegation.Status == DelegationStatuses.Active)
            person.LastSignInDate = (await userAccounts.FindByEmailAsync(delegation.DelegateEmail, cancellationToken))?.AssociationsRefreshedDate;

        return person;
    }

    private static int RoleRank(string role)
    {
        var rank = Array.IndexOf(RoleOrder, role);
        return rank < 0 ? RoleOrder.Length : rank;
    }
}