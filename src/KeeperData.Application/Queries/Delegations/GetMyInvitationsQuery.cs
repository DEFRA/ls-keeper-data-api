using FluentValidation;
using KeeperData.Core.DTOs;
using KeeperData.Core.Documents;
using KeeperData.Core.Repositories;

namespace KeeperData.Application.Queries.Delegations;

/// <summary>
/// Invitations waiting for the verified recipient (LKPR-437). The recipient email is taken only from the
/// API-verified identity token, never from the URL or request body.
/// </summary>
public record GetMyInvitationsQuery(string RecipientEmail) : IQuery<List<DelegationDto>>;

public class GetMyInvitationsQueryValidator : AbstractValidator<GetMyInvitationsQuery>
{
    public GetMyInvitationsQueryValidator() =>
        RuleFor(x => x.RecipientEmail).NotEmpty().MaximumLength(320).EmailAddress();
}

public class GetMyInvitationsQueryHandler(
    IDelegationsRepository delegations,
    IUserAccountsRepository accounts,
    InvitationDetailsService details)
    : IQueryHandler<GetMyInvitationsQuery, List<DelegationDto>>
{
    public async Task<List<DelegationDto>> Handle(GetMyInvitationsQuery request, CancellationToken cancellationToken)
    {
        // Invited emails are stored in lower case.
        var email = request.RecipientEmail.Trim().ToLowerInvariant();
        var found = await delegations.FindAsync(
            x => x.DelegateEmail == email && x.Status == DelegationStatuses.Invited, cancellationToken);

        var results = new List<DelegationDto>(found.Count);
        foreach (var invitation in found.OrderBy(x => x.CreatedDate))
        {
            // Expiry is evaluated on read, so an invitation past its date is left out without changing it.
            var dto = (await details.GetAsync(invitation, cancellationToken)).Invitation;
            if (dto.Status != DelegationStatuses.Invited) continue;
            dto.CoversAllHoldings = await CoversAllHoldings(invitation, cancellationToken);
            results.Add(dto);
        }
        return results;
    }

    // The business's holdings are those its CPH holders hold for it, as People with access finds them.
    private async Task<bool> CoversAllHoldings(DelegationDocument invitation, CancellationToken cancellationToken)
    {
        var holders = await accounts.FindAsync(
            x => !x.Deleted && x.CphAssociations.Any(a => a.PartyId == invitation.BusinessId), cancellationToken);
        var held = holders.SelectMany(x => x.CphNumbersHeldFor(invitation.BusinessId)).ToHashSet();
        return held.Count > 0 && held.IsSubsetOf(invitation.CphNumbers);
    }
}