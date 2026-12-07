using KeeperData.Core.Documents;

namespace KeeperData.Core.Repositories;

public interface IDelegationsRepository : IGenericRepository<DelegationDocument>
{
    /// <summary>
    /// Finds a person's invited or active delegation for a business.
    /// </summary>
    Task<DelegationDocument?> FindLiveAsync(string businessId, string delegateEmail, CancellationToken cancellationToken = default);
}