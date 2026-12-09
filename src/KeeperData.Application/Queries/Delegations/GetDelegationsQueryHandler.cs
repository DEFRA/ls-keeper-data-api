using KeeperData.Core.Documents;
using KeeperData.Core.DTOs;
using KeeperData.Core.Exceptions;
using KeeperData.Core.Repositories;

namespace KeeperData.Application.Queries.Delegations;

public class GetDelegationsQueryHandler(
    IDelegationsRepository delegations,
    IUserAccountsRepository userAccounts)
    : IQueryHandler<GetDelegationsQuery, List<DelegationDto>>
{
    public async Task<List<DelegationDto>> Handle(GetDelegationsQuery request, CancellationToken cancellationToken)
    {
        // The caller only tells us who is asking, so their right to see the list is checked here.
        var account = await userAccounts.GetByIdAsync(request.AccountId, cancellationToken);

        if (account.CphNumbersHeldFor(request.BusinessId).Count == 0)
            throw new ForbiddenException("You can only see who has access to a business you are the CPH holder for.");

        var found = await delegations.FindAsync(x => x.BusinessId == request.BusinessId, cancellationToken);
        var now = DateTime.UtcNow;

        // A new invitation replaces an expired one, so only each person's latest counts.
        return found
            .GroupBy(x => x.DelegateEmail)
            .Select(x => x.MaxBy(d => d.CreatedDate)!.ToDto(now))
            .OrderBy(x => x.DelegateName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}