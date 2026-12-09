using FluentValidation;
using KeeperData.Core.DTOs;

namespace KeeperData.Application.Queries.Delegations;

/// <summary>
/// Lists the people who have, or have been invited to have, delegated access to a business.
/// </summary>
public record GetDelegationsQuery(string AccountId, string BusinessId) : IQuery<List<DelegationDto>>;

public class GetDelegationsQueryValidator : AbstractValidator<GetDelegationsQuery>
{
    public GetDelegationsQueryValidator()
    {
        RuleFor(x => x.AccountId).NotEmpty().MaximumLength(256);
        RuleFor(x => x.BusinessId).NotEmpty().MaximumLength(256);
    }
}