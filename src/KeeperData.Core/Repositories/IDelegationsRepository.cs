using KeeperData.Core.Documents;

namespace KeeperData.Core.Repositories;

public interface IDelegationsRepository : IGenericRepository<DelegationDocument>
{
    Task<bool> TryExpireAsync(DelegationDocument invitation, DateTime now, CancellationToken cancellationToken = default);

    Task<bool> TryRespondAsync(DelegationDocument invitation, string accountId, string status, DelegationAuditEntry audit, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds a person's invited or active delegation for a business.
    /// </summary>
    Task<DelegationDocument?> FindLiveAsync(string businessId, string delegateEmail, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds an account's active delegations for a business in a role.
    /// </summary>
    Task<List<DelegationDocument>> FindActiveAsync(string accountId, string businessId, string role, CancellationToken cancellationToken = default);
}