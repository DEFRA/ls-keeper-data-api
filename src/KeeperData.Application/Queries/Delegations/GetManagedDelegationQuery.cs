using KeeperData.Application.Services.Delegations;
using KeeperData.Core.DTOs;

namespace KeeperData.Application.Queries.Delegations;

public record GetManagedDelegationQuery(string InvitationId, string Subject, string BusinessId)
    : IQuery<InvitationDetailsDto>, IManageDelegationRequest;

public class GetManagedDelegationQueryValidator : ManageDelegationRequestValidator<GetManagedDelegationQuery>;

public class GetManagedDelegationQueryHandler(DelegationManagementService management, InvitationDetailsService details)
    : IQueryHandler<GetManagedDelegationQuery, InvitationDetailsDto>
{
    public async Task<InvitationDetailsDto> Handle(GetManagedDelegationQuery request, CancellationToken cancellationToken)
    {
        var (invitation, _) = await management.GetAsync(request.InvitationId, request.Subject, request.BusinessId, cancellationToken);
        return await details.GetAsync(invitation, cancellationToken);
    }
}