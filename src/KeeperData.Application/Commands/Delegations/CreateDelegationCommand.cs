using FluentValidation;
using KeeperData.Core.DTOs;
using System.Text.RegularExpressions;

namespace KeeperData.Application.Commands.Delegations;

/// <summary>
/// Invites a person to be a delegate on some of a business's holdings. The invitation grants no access.
/// </summary>
public record CreateDelegationCommand(
    string DelegatorAccountId,
    string BusinessId,
    string DelegateName,
    string DelegateEmail,
    IReadOnlyList<string> CphNumbers) : ICommand<DelegationDto>;

public partial class CreateDelegationCommandValidator : AbstractValidator<CreateDelegationCommand>
{
    public CreateDelegationCommandValidator()
    {
        RuleFor(x => x.DelegatorAccountId).NotEmpty().MaximumLength(256);
        RuleFor(x => x.BusinessId).NotEmpty().MaximumLength(256);
        RuleFor(x => x.DelegateName).NotEmpty().MaximumLength(256);
        RuleFor(x => x.DelegateEmail).NotEmpty().MaximumLength(320).EmailAddress();
        RuleFor(x => x.CphNumbers).NotEmpty();
        RuleForEach(x => x.CphNumbers).NotEmpty().Matches(CphNumberRegex());
    }

    [GeneratedRegex(@"^\d{2}/\d{3}/\d{4}\z")]
    private static partial Regex CphNumberRegex();
}