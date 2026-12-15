namespace KeeperData.Application.Commands.Delegations;

// Identity fields are populated exclusively from the independently verified ID token.
public record DeclineInvitationCommand(string InvitationId, string Subject, string RecipientEmail) : IInvitationResponseCommand;

public class DeclineInvitationCommandValidator : InvitationResponseCommandValidator<DeclineInvitationCommand>;