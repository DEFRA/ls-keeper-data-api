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
    public async Task<bool> TryWithdrawAsync(DelegationDocument invitation, DelegationAuditEntry audit, CancellationToken cancellationToken = default)
    {
        // Competes with recipient responses on the same pending record; audit and status change together.
        var filter = Builders<DelegationDocument>.Filter.Where(x =>
            x.Id == invitation.Id && x.Status == DelegationStatuses.Invited && x.InvitationExpiresDate > audit.Date);
        var update = Builders<DelegationDocument>.Update
            .Set(x => x.Status, DelegationStatuses.Withdrawn)
            .Set(x => x.LastUpdatedDate, audit.Date)
            .Unset(x => x.LiveKey)
            .Push(x => x.AuditTrail, audit);
        var result = await _collection.UpdateOneAsync(filter, update, cancellationToken: cancellationToken);
        return result.ModifiedCount == 1;
    }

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

    public Task<List<DelegationDocument>> FindActiveAsync(string accountId, string businessId, CancellationToken cancellationToken = default) =>
        FindAsync(x => x.DelegateAccountId == accountId &&
                       x.BusinessId == businessId &&
                       x.Status == DelegationStatuses.Active, cancellationToken);

    public async Task<bool> TryChangeRolesAsync(DelegationDocument delegation, string role, List<string>? keeperAdministratorCphNumbers, DelegationAuditEntry audit, CancellationToken cancellationToken = default)
    {
        // The new roles were worked out from the delegation as it was read, so a change made since then wins.
        var filter = Builders<DelegationDocument>.Filter.Where(x =>
            x.Id == delegation.Id && x.Status == DelegationStatuses.Active &&
            x.LastUpdatedDate == delegation.LastUpdatedDate);
        var update = Builders<DelegationDocument>.Update
            .Set(x => x.Role, role)
            .Set(x => x.LastUpdatedDate, audit.Date)
            .Push(x => x.AuditTrail, audit);
        update = keeperAdministratorCphNumbers is null
            ? update.Unset(x => x.KeeperAdministratorCphNumbers)
            : update.Set(x => x.KeeperAdministratorCphNumbers, keeperAdministratorCphNumbers);
        var result = await _collection.UpdateOneAsync(filter, update, cancellationToken: cancellationToken);
        return result.ModifiedCount == 1;
    }
}