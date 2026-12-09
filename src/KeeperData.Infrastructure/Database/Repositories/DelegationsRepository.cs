using KeeperData.Core.Documents;
using KeeperData.Core.Repositories;
using KeeperData.Infrastructure.Database.Configuration;
using Microsoft.Extensions.Options;
using MongoDB.Driver;

namespace KeeperData.Infrastructure.Database.Repositories;

public class DelegationsRepository(
    IOptions<MongoConfig> mongoConfig,
    IMongoClient client)
    : GenericRepository<DelegationDocument>(
        mongoConfig,
        client), IDelegationsRepository
{
    public Task<DelegationDocument?> FindLiveAsync(string businessId, string delegateEmail, CancellationToken cancellationToken = default)
    {
        var liveKey = DelegationDocument.BuildLiveKey(businessId, delegateEmail);

        return FindOneAsync(x => x.LiveKey == liveKey, cancellationToken);
    }
}