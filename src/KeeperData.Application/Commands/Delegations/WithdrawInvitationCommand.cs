using KeeperData.Application.Services.Delegations;
using KeeperData.Core.DTOs;

namespace KeeperData.Application.Commands.Delegations;

public record WithdrawInvitationCommand(string InvitationId, string Subject, string BusinessId)
    : ICommand<DelegationDto>, IManageDelegationRequest;

public class WithdrawInvitationCommandValidator : ManageDelegationRequestValidator<WithdrawInvitationCommand>;