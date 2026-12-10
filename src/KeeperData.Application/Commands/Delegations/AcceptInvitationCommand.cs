using FluentValidation;
using KeeperData.Core.DTOs;

namespace KeeperData.Application.Commands.Delegations;

// Identity fields are populated exclusively from the independently verified ID token.
public record AcceptInvitationCommand(string InvitationId, string Subject, string RecipientEmail) : ICommand<DelegationDto>;

public class AcceptInvitationCommandValidator : AbstractValidator<AcceptInvitationCommand>
{
    public AcceptInvitationCommandValidator()
    {
        RuleFor(x => x.InvitationId).Must(x => Guid.TryParse(x, out _));
        RuleFor(x => x.Subject).NotEmpty().MaximumLength(256);
        RuleFor(x => x.RecipientEmail).NotEmpty().MaximumLength(320).EmailAddress();
    }
}