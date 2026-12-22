using KeeperData.Core.Documents;

namespace KeeperData.Core.Repositories;

public interface IDelegationsRepository : IGenericRepository<DelegationDocument>
{
    Task<bool> TryWithdrawAsync(DelegationDocument invitation, DelegationAuditEntry audit, CancellationToken cancellationToken = default);

    Task<bool> TryExpireAsync(DelegationDocument invitation, DateTime now, CancellationToken cancellationToken = default);

    Task<bool> TryRespondAsync(DelegationDocument invitation, string accountId, string status, DelegationAuditEntry audit, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds a person's invited or active delegation for a business.
    /// </summary>
    Task<DelegationDocument?> FindLiveAsync(string businessId, string delegateEmail, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds an account's active delegations for a business.
    /// </summary>
    Task<List<DelegationDocument>> FindActiveAsync(string accountId, string businessId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Stores an active delegation's changed roles with the audit entry, in one write. False if the
    /// delegation is no longer active, or has changed since it was read.
    /// </summary>
    Task<bool> TryChangeRolesAsync(DelegationDocument delegation, string role, List<string>? keeperAdministratorCphNumbers, DelegationAuditEntry audit, CancellationToken cancellationToken = default);
}