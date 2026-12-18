using KeeperData.Application.Services.Delegations;
using KeeperData.Core.Documents;
using KeeperData.Core.DTOs;
using KeeperData.Core.Exceptions;
using KeeperData.Core.Repositories;

namespace KeeperData.Application.Queries.Delegations;

public class GetDelegationsQueryHandler(
    IDelegationsRepository delegations,
    IUserAccountsRepository userAccounts,
    AppointmentService appointments)
    : IQueryHandler<GetDelegationsQuery, List<DelegationDto>>
{
    public async Task<List<DelegationDto>> Handle(GetDelegationsQuery request, CancellationToken cancellationToken)
    {
        // The caller only tells us who is asking, so their right to see the list is checked here.
        var account = await userAccounts.GetByIdAsync(request.AccountId, cancellationToken);

        if ((await appointments.HoldingsAdministeredAsync(account, request.BusinessId, cancellationToken)).Count == 0)
            throw new ForbiddenException("You can only see who has access to a business you administer.");

        var found = await delegations.FindAsync(x => x.BusinessId == request.BusinessId, cancellationToken);

        return found
            .LatestPerPerson(DateTime.UtcNow)
            .OrderBy(x => x.DelegateName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}