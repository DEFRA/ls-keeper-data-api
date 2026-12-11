using FluentValidation;
using KeeperData.Core.DTOs;

namespace KeeperData.Application.Queries.Delegations;

/// <summary>
/// Lists everyone who can act for a business, or has been invited to: its CPH holders and its delegates.
/// </summary>
public record GetPeopleWithAccessQuery(string AccountId, string BusinessId) : IQuery<List<PersonWithAccessDto>>;

public class GetPeopleWithAccessQueryValidator : AbstractValidator<GetPeopleWithAccessQuery>
{
    public GetPeopleWithAccessQueryValidator()
    {
        RuleFor(x => x.AccountId).NotEmpty().MaximumLength(256);
        RuleFor(x => x.BusinessId).NotEmpty().MaximumLength(256);
    }
}