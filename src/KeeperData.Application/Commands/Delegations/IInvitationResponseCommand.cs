using FluentValidation;
using KeeperData.Core.DTOs;

namespace KeeperData.Application.Commands.Delegations;

public interface IInvitationResponseCommand : ICommand<DelegationDto>
{
    string InvitationId { get; }
    string Subject { get; }
    string RecipientEmail { get; }
}

public abstract class InvitationResponseCommandValidator<T> : AbstractValidator<T> where T : IInvitationResponseCommand
{
    protected InvitationResponseCommandValidator()
    {
        RuleFor(x => x.InvitationId).NotEmpty().Must(x => Guid.TryParse(x, out _));
        RuleFor(x => x.Subject).NotEmpty().MaximumLength(256);
        RuleFor(x => x.RecipientEmail).NotEmpty().MaximumLength(320).EmailAddress();
    }
}