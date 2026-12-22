using System.Text.Json.Serialization;

namespace KeeperData.Core.DTOs;

/// <summary>
/// A person's delegated access to some of a business's holdings.
/// </summary>
public class DelegationDto
{
    [JsonPropertyName("id")]
    public required string Id { get; set; }

    /// <summary>
    /// The SAM customer number of the party which holds the CPHs.
    /// </summary>
    /// <example>C1000001</example>
    [JsonPropertyName("businessId")]
    public required string BusinessId { get; set; }

    /// <example>Tom Brown</example>
    [JsonPropertyName("delegateName")]
    public required string DelegateName { get; set; }

    /// <example>tom.brown@example.com</example>
    [JsonPropertyName("delegateEmail")]
    public required string DelegateEmail { get; set; }

    /// <example>delegate</example>
    [JsonPropertyName("role")]
    public required string Role { get; set; }

    /// <summary>
    /// The holdings the person can work on once they accept.
    /// </summary>
    [JsonPropertyName("cphNumbers")]
    public List<string> CphNumbers { get; set; } = [];

    /// <summary>
    /// Those of cphNumbers on which the person is a keeper administrator, or will be once they accept: all of
    /// them when role is keeper-administrator, or only some for a delegate.
    /// </summary>
    [JsonPropertyName("keeperAdministratorCphNumbers")]
    public List<string> KeeperAdministratorCphNumbers { get; set; } = [];

    /// <example>invited</example>
    [JsonPropertyName("status")]
    public required string Status { get; set; }

    /// <summary>
    /// The name of the person who sent the invitation.
    /// </summary>
    /// <example>Jane Farmer</example>
    [JsonPropertyName("invitedBy")]
    public string? InvitedBy { get; set; }

    /// <summary>
    /// When the invitation lapses if it has not been accepted.
    /// </summary>
    [JsonPropertyName("invitationExpiresDate")]
    public DateTime InvitationExpiresDate { get; set; }

    [JsonPropertyName("createdDate")]
    public DateTime CreatedDate { get; set; }

    [JsonPropertyName("businessName")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? BusinessName { get; set; }

    [JsonPropertyName("holdings")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<InvitationHoldingDto>? Holdings { get; set; }

    /// <summary>
    /// Whether the invitation covers every holding the business has a CPH holder for, so the recipient can
    /// be told it is for all of them (LKPR-437). Only set when listing the recipient's own invitations.
    /// </summary>
    [JsonPropertyName("coversAllHoldings")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? CoversAllHoldings { get; set; }
}