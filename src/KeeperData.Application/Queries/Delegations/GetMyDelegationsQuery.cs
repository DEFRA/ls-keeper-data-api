using FluentValidation;
using KeeperData.Core.DTOs;
using KeeperData.Core.Documents;
using KeeperData.Core.Repositories;

namespace KeeperData.Application.Queries.Delegations;

public record GetMyDelegationsQuery(string Subject) : IQuery<List<DelegationDto>>;
public class GetMyDelegationsQueryValidator : AbstractValidator<GetMyDelegationsQuery>
{
    public GetMyDelegationsQueryValidator() => RuleFor(x => x.Subject).NotEmpty().MaximumLength(256);
}

public class GetMyDelegationsQueryHandler(
    IDelegationsRepository delegations,
    IUserAccountsRepository accounts,
    InvitationDetailsService details)
    : IQueryHandler<GetMyDelegationsQuery, List<DelegationDto>>
{
    public async Task<List<DelegationDto>> Handle(GetMyDelegationsQuery request, CancellationToken cancellationToken)
    {
        var account = await accounts.FindBySubjectAsync(request.Subject, cancellationToken);
        if (account is null || account.Deleted) return [];
        // Bound account identity, not an email lookup or a caller-supplied account ID.
        var found = await delegations.FindAsync(x => x.DelegateAccountId == account.Id && x.Status == DelegationStatuses.Active, cancellationToken);
        var results = new List<DelegationDto>(found.Count);
        foreach (var delegation in found)
            results.Add((await details.GetAsync(delegation, cancellationToken)).Invitation);
        return results;
    }
}