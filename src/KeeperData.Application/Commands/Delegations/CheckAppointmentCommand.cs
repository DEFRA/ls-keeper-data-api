using FluentValidation;
using KeeperData.Application.Services.Delegations;
using KeeperData.Core.Documents;
using KeeperData.Core.DTOs;
using KeeperData.Core.Exceptions;
using KeeperData.Core.Repositories;

namespace KeeperData.Application.Commands.Delegations;

/// <summary>
/// Checks whether a person can be appointed to a business, before the holdings are chosen (LKPR-392,
/// US-KA-01 AC2). A refusal is recorded in the audit trail, so this is a command.
/// </summary>
public record CheckAppointmentCommand(
    string AppointerAccountId,
    string BusinessId,
    string Name,
    string Email,
    string Role) : ICommand<AppointmentCheckDto>;

public class CheckAppointmentCommandValidator : AbstractValidator<CheckAppointmentCommand>
{
    public CheckAppointmentCommandValidator()
    {
        RuleFor(x => x.AppointerAccountId).NotEmpty().MaximumLength(256);
        RuleFor(x => x.BusinessId).NotEmpty().MaximumLength(256);
        RuleFor(x => x.Name).NotEmpty().MaximumLength(256);
        RuleFor(x => x.Email).NotEmpty().MaximumLength(320).EmailAddress();
        RuleFor(x => x.Role).Must(DelegationRoles.Appointable.Contains)
            .WithMessage("Role must be delegate or keeper-administrator.");
    }
}

public class CheckAppointmentCommandHandler(
    IUserAccountsRepository userAccounts,
    AppointmentService appointments)
    : ICommandHandler<CheckAppointmentCommand, AppointmentCheckDto>
{
    public async Task<AppointmentCheckDto> Handle(CheckAppointmentCommand request, CancellationToken cancellationToken)
    {
        // The caller only tells us who is acting, so their right to appoint is checked here.
        var appointer = await userAccounts.GetByIdAsync(request.AppointerAccountId, cancellationToken);
        var administered = await appointments.HoldingsAdministeredAsync(appointer, request.BusinessId, cancellationToken);

        if (appointer is null || administered.Count == 0)
            throw new ForbiddenException("You can only appoint people to a business you administer.");

        var reason = await appointments.RejectionReasonAsync(appointer, request.BusinessId, request.Email, cancellationToken);

        if (reason is not null)
        {
            await appointments.RecordRejectionAsync(
                appointer,
                new Appointment(request.BusinessId, request.Name, request.Email, request.Role, []),
                reason,
                cancellationToken);
        }

        return new AppointmentCheckDto { Eligible = reason is null, Reason = reason };
    }
}