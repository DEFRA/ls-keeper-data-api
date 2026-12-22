using KeeperData.Core.Attributes;
using KeeperData.Core.Repositories;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Driver;
using System.Text.Json.Serialization;

namespace KeeperData.Core.Documents;

/// <summary>
/// A person's delegated access to some of a business's holdings. It starts as an invitation, and grants
/// nothing until it is accepted. The audit trail is part of the document, so a change and its audit entry
/// are written atomically.
/// </summary>
[CollectionName("delegations")]
public class DelegationDocument : IEntity, IContainsIndexes
{
    [BsonId]
    [BsonElement("id")]
    [JsonPropertyName("id")]
    public required string Id { get; set; }

    /// <summary>
    /// The SAM customer number of the party which holds the CPHs.
    /// </summary>
    [BsonElement("businessId")]
    [JsonPropertyName("businessId")]
    public required string BusinessId { get; set; }

    [BsonElement("delegatorAccountId")]
    [JsonPropertyName("delegatorAccountId")]
    public required string DelegatorAccountId { get; set; }

    [BsonElement("delegateName")]
    [JsonPropertyName("delegateName")]
    public required string DelegateName { get; set; }

    /// <summary>
    /// The invited email address, in lower case.
    /// </summary>
    [BsonElement("delegateEmail")]
    [JsonPropertyName("delegateEmail")]
    public required string DelegateEmail { get; set; }

    [BsonElement("delegateAccountId")]
    [JsonPropertyName("delegateAccountId")]
    [BsonIgnoreIfNull]
    public string? DelegateAccountId { get; set; }

    [BsonElement("role")]
    [JsonPropertyName("role")]
    public required string Role { get; set; }

    [BsonElement("cphNumbers")]
    [JsonPropertyName("cphNumbers")]
    public List<string> CphNumbers { get; set; } = [];

    /// <summary>
    /// The holdings a delegate is a keeper administrator on, when that is only some of them (LKPR-433,
    /// US-KA-07). Null when Role applies to every holding. Use AdministeredCphNumbers to read it.
    /// </summary>
    [BsonElement("keeperAdministratorCphNumbers")]
    [JsonPropertyName("keeperAdministratorCphNumbers")]
    [BsonIgnoreIfNull]
    public List<string>? KeeperAdministratorCphNumbers { get; set; }

    [BsonElement("status")]
    [JsonPropertyName("status")]
    public required string Status { get; set; }

    /// <summary>
    /// Set only while the delegation is invited or active. Uniquely indexed, so a person can have one
    /// live delegation per business. A sparse index rather than a partial one, for DocumentDB.
    /// </summary>
    [BsonElement("liveKey")]
    [JsonPropertyName("liveKey")]
    [BsonIgnoreIfNull]
    public string? LiveKey { get; set; }

    [BsonElement("invitationExpiresDate")]
    [JsonPropertyName("invitationExpiresDate")]
    public DateTime InvitationExpiresDate { get; set; }

    [BsonElement("createdDate")]
    [JsonPropertyName("createdDate")]
    public DateTime CreatedDate { get; set; }

    [BsonElement("lastUpdatedDate")]
    [JsonPropertyName("lastUpdatedDate")]
    public DateTime LastUpdatedDate { get; set; }

    [BsonElement("auditTrail")]
    [JsonPropertyName("auditTrail")]
    public List<DelegationAuditEntry> AuditTrail { get; set; } = [];

    public static string BuildLiveKey(string businessId, string delegateEmail) =>
        $"{businessId}|{delegateEmail.ToLowerInvariant()}";

    public static IEnumerable<CreateIndexModel<BsonDocument>> GetIndexModels() =>
    [
        new CreateIndexModel<BsonDocument>(
            Builders<BsonDocument>.IndexKeys.Ascending("liveKey"),
            new CreateIndexOptions { Name = "uidx_liveKey", Unique = true, Sparse = true }),
        new CreateIndexModel<BsonDocument>(
            Builders<BsonDocument>.IndexKeys.Ascending("businessId"),
            new CreateIndexOptions { Name = "idx_businessId" }),
        new CreateIndexModel<BsonDocument>(
            Builders<BsonDocument>.IndexKeys.Ascending("delegateAccountId").Ascending("status"),
            new CreateIndexOptions { Name = "idx_delegateAccountId_status", Sparse = true })
    ];
}

/// <summary>
/// One recorded event in a delegation's life.
/// </summary>
public class DelegationAuditEntry : INestedEntity
{
    [BsonElement("id")]
    [JsonPropertyName("id")]
    public string IdentifierId { get; set; } = Guid.NewGuid().ToString();

    [BsonElement("date")]
    [JsonPropertyName("date")]
    public DateTime Date { get; set; }

    [BsonElement("action")]
    [JsonPropertyName("action")]
    public required string Action { get; set; }

    /// <summary>
    /// The user account which acted. Null when the system did.
    /// </summary>
    [BsonElement("actorAccountId")]
    [JsonPropertyName("actorAccountId")]
    public string? ActorAccountId { get; set; }

    [BsonElement("actorName")]
    [JsonPropertyName("actorName")]
    public required string ActorName { get; set; }

    [BsonElement("recipientEmail")]
    [JsonPropertyName("recipientEmail")]
    public required string RecipientEmail { get; set; }

    [BsonElement("businessId")]
    [JsonPropertyName("businessId")]
    public required string BusinessId { get; set; }

    [BsonElement("role")]
    [JsonPropertyName("role")]
    public required string Role { get; set; }

    [BsonElement("cphNumbers")]
    [JsonPropertyName("cphNumbers")]
    public List<string> CphNumbers { get; set; } = [];

    /// <summary>
    /// The delegation's status after the event.
    /// </summary>
    [BsonElement("outcome")]
    [JsonPropertyName("outcome")]
    public required string Outcome { get; set; }
}

public static class DelegationStatuses
{
    public const string Active = "active";
    public const string Declined = "declined";
    public const string Withdrawn = "withdrawn";
    public const string Invited = "invited";
    public const string Expired = "expired";
}

public static class DelegationRoles
{
    public const string Delegate = "delegate";

    /// <summary>
    /// Administers the business on the holdings they were given, as a CPH holder does: they can see who has
    /// access and appoint delegates and other keeper administrators (LKPR-392, US-KA-01).
    /// </summary>
    public const string KeeperAdministrator = "keeper-administrator";

    /// <summary>
    /// The roles a person can be invited to.
    /// </summary>
    public static readonly IReadOnlyList<string> Appointable = [KeeperAdministrator, Delegate];
}

public static class DelegationAuditActions
{
    public const string InvitationAccepted = "invitation-accepted";
    public const string InvitationDeclined = "invitation-declined";
    public const string InvitationWithdrawn = "invitation-withdrawn";
    public const string InvitationCreated = "invitation-created";
    public const string InvitationExpired = "invitation-expired";
    public const string PromotedToKeeperAdministrator = "promoted-to-keeper-administrator";
    public const string DemotedToDelegate = "demoted-to-delegate";
}