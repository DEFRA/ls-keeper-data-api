using FluentValidation;
using KeeperData.Core.Documents;
using KeeperData.Core.DTOs;
using System.Text.RegularExpressions;

namespace KeeperData.Application.Commands.Delegations;

/// <summary>
/// Invites a person to be a delegate or a keeper administrator on some of a business's holdings. The
/// invitation grants no access.
/// </summary>
public record CreateDelegationCommand(
    string DelegatorAccountId,
    string BusinessId,
    string DelegateName,
    string DelegateEmail,
    IReadOnlyList<string> CphNumbers,
    string Role = DelegationRoles.Delegate) : ICommand<DelegationDto>;

public partial class CreateDelegationCommandValidator : AbstractValidator<CreateDelegationCommand>
{
    public CreateDelegationCommandValidator()
    {
        RuleFor(x => x.DelegatorAccountId).NotEmpty().MaximumLength(256);
        RuleFor(x => x.BusinessId).NotEmpty().MaximumLength(256);
        RuleFor(x => x.DelegateName).NotEmpty().MaximumLength(256);
        RuleFor(x => x.DelegateEmail).NotEmpty().MaximumLength(320).EmailAddress();
        RuleFor(x => x.Role).Must(DelegationRoles.Appointable.Contains)
            .WithMessage("Role must be delegate or keeper-administrator.");
        RuleFor(x => x.CphNumbers).NotEmpty();
        RuleForEach(x => x.CphNumbers).NotEmpty().Matches(CphNumberRegex());
    }

    [GeneratedRegex(@"^\d{2}/\d{3}/\d{4}\z")]
    internal static partial Regex CphNumberRegex();
}