using KeeperData.Core.Attributes;
using KeeperData.Core.Repositories;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Driver;
using System.Text.Json.Serialization;

namespace KeeperData.Core.Documents;

/// <summary>
/// An appointment that was refused because the person could not be appointed, such as someone trying to
/// appoint themselves (LKPR-392, US-KA-01 AC2 and AC4). A refused appointment creates no delegation, so its
/// audit record is kept here.
/// </summary>
[CollectionName("appointmentRejections")]
public class AppointmentRejectionDocument : IEntity, IContainsIndexes
{
    [BsonId]
    [BsonElement("id")]
    [JsonPropertyName("id")]
    public required string Id { get; set; }

    [BsonElement("date")]
    [JsonPropertyName("date")]
    public DateTime Date { get; set; }

    /// <summary>
    /// The user account which tried to make the appointment.
    /// </summary>
    [BsonElement("actorAccountId")]
    [JsonPropertyName("actorAccountId")]
    public required string ActorAccountId { get; set; }

    [BsonElement("actorName")]
    [JsonPropertyName("actorName")]
    public required string ActorName { get; set; }

    [BsonElement("recipientName")]
    [JsonPropertyName("recipientName")]
    public required string RecipientName { get; set; }

    /// <summary>
    /// The email address given for the person, in lower case.
    /// </summary>
    [BsonElement("recipientEmail")]
    [JsonPropertyName("recipientEmail")]
    public required string RecipientEmail { get; set; }

    [BsonElement("businessId")]
    [JsonPropertyName("businessId")]
    public required string BusinessId { get; set; }

    [BsonElement("role")]
    [JsonPropertyName("role")]
    public required string Role { get; set; }

    /// <summary>
    /// The holdings chosen, if the appointment got that far.
    /// </summary>
    [BsonElement("cphNumbers")]
    [JsonPropertyName("cphNumbers")]
    public List<string> CphNumbers { get; set; } = [];

    /// <summary>
    /// Why the appointment was refused: one of <see cref="AppointmentRejectionReasons"/>.
    /// </summary>
    [BsonElement("reason")]
    [JsonPropertyName("reason")]
    public required string Reason { get; set; }

    [BsonElement("outcome")]
    [JsonPropertyName("outcome")]
    public string Outcome { get; set; } = AppointmentOutcomes.Rejected;

    public static IEnumerable<CreateIndexModel<BsonDocument>> GetIndexModels() =>
    [
        new CreateIndexModel<BsonDocument>(
            Builders<BsonDocument>.IndexKeys.Ascending("businessId").Descending("date"),
            new CreateIndexOptions { Name = "idx_businessId_date" })
    ];
}

public static class AppointmentOutcomes
{
    public const string Rejected = "rejected";
}

/// <summary>
/// The eligibility rules for an appointment. These are the only rules agreed so far.
/// </summary>
public static class AppointmentRejectionReasons
{
    /// <summary>
    /// The person tried to appoint themselves.
    /// </summary>
    public const string Self = "self";

    /// <summary>
    /// The person already has access to the business, or an invitation waiting.
    /// </summary>
    public const string Existing = "existing";
}