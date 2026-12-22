using FluentValidation;

namespace KeeperData.Application.Services.Delegations;

public interface IManageDelegationRequest
{
    string InvitationId { get; }
    string Subject { get; }
    string BusinessId { get; }
}

public abstract class ManageDelegationRequestValidator<T> : AbstractValidator<T> where T : IManageDelegationRequest
{
    protected ManageDelegationRequestValidator()
    {
        RuleFor(x => x.InvitationId).NotEmpty().Must(x => Guid.TryParse(x, out _));
        RuleFor(x => x.Subject).NotEmpty().MaximumLength(256);
        RuleFor(x => x.BusinessId).NotEmpty().MaximumLength(256);
    }
}