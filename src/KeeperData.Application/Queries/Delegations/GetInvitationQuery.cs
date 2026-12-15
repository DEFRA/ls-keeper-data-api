using FluentValidation;
using KeeperData.Core.DTOs;

namespace KeeperData.Application.Queries.Delegations;

/// <summary>The recipient email is taken only from the API-verified identity token.</summary>
public record GetInvitationQuery(string InvitationId, string RecipientEmail) : IQuery<InvitationDetailsDto>;

public class GetInvitationQueryValidator : AbstractValidator<GetInvitationQuery>
{
    public GetInvitationQueryValidator()
    {
        RuleFor(x => x.InvitationId).NotEmpty().Must(x => Guid.TryParse(x, out _));
        RuleFor(x => x.RecipientEmail).NotEmpty().MaximumLength(320).EmailAddress();
    }
}