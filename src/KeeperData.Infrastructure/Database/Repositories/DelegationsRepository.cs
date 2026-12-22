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
    public async Task<bool> TryExpireAsync(DelegationDocument invitation, DateTime now, CancellationToken cancellationToken = default)
    {
        var filter = Builders<DelegationDocument>.Filter.Where(x => x.Id == invitation.Id &&
            x.Status == DelegationStatuses.Invited && x.InvitationExpiresDate <= now);
        var result = await _collection.ReplaceOneAsync(filter, invitation, cancellationToken: cancellationToken);
        return result.ModifiedCount == 1;
    }

    public async Task<bool> TryRespondAsync(DelegationDocument invitation, string accountId, string status, DelegationAuditEntry audit, CancellationToken cancellationToken = default)
    {
        // One write stores the relationship and audit. A concurrent response or expiry loses.
        var filter = Builders<DelegationDocument>.Filter.Where(x =>
            x.Id == invitation.Id && x.Status == DelegationStatuses.Invited &&
            x.InvitationExpiresDate > audit.Date);
        var update = Builders<DelegationDocument>.Update
            .Set(x => x.Status, status)
            .Set(x => x.DelegateAccountId, accountId)
            .Set(x => x.LastUpdatedDate, audit.Date)
            .Push(x => x.AuditTrail, audit);
        if (status == DelegationStatuses.Declined) update = update.Unset(x => x.LiveKey);
        var result = await _collection.UpdateOneAsync(filter, update, cancellationToken: cancellationToken);
        return result.ModifiedCount == 1;
    }

    public Task<DelegationDocument?> FindLiveAsync(string businessId, string delegateEmail, CancellationToken cancellationToken = default)
    {
        var liveKey = DelegationDocument.BuildLiveKey(businessId, delegateEmail);

        return FindOneAsync(x => x.LiveKey == liveKey, cancellationToken);
    }

    public Task<List<DelegationDocument>> FindActiveAsync(string accountId, string businessId, string role, CancellationToken cancellationToken = default) =>
        FindAsync(x => x.DelegateAccountId == accountId &&
                       x.BusinessId == businessId &&
                       x.Status == DelegationStatuses.Active &&
                       x.Role == role, cancellationToken);
}