namespace KeeperData.Application.Commands.Delegations;

// Identity fields are populated exclusively from the independently verified ID token.
public record AcceptInvitationCommand(string InvitationId, string Subject, string RecipientEmail) : IInvitationResponseCommand;

public class AcceptInvitationCommandValidator : InvitationResponseCommandValidator<AcceptInvitationCommand>;