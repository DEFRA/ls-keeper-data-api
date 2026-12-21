using System.Text.Json.Serialization;

namespace KeeperData.Core.DTOs;

/// <summary>
/// A person who can act for a business, or who has been invited to: a CPH holder or a delegate.
/// </summary>
public class PersonWithAccessDto
{
    /// <example>Tom Brown</example>
    [JsonPropertyName("name")]
    public required string Name { get; set; }

    /// <example>tom.brown@example.com</example>
    [JsonPropertyName("email")]
    public required string Email { get; set; }

    /// <summary>
    /// cph-holder or delegate.
    /// </summary>
    /// <example>delegate</example>
    [JsonPropertyName("role")]
    public required string Role { get; set; }

    /// <summary>
    /// The holdings the person can work on, or will be able to once they accept.
    /// </summary>
    [JsonPropertyName("cphNumbers")]
    public List<string> CphNumbers { get; set; } = [];

    /// <summary>
    /// Those of cphNumbers on which the person is a keeper administrator, or will be once they accept: all of
    /// them when role is keeper-administrator, or the ones a delegate has been promoted on.
    /// </summary>
    [JsonPropertyName("keeperAdministratorCphNumbers")]
    public List<string> KeeperAdministratorCphNumbers { get; set; } = [];

    /// <summary>
    /// active, invited or expired. A CPH holder is always active.
    /// </summary>
    /// <example>active</example>
    [JsonPropertyName("status")]
    public required string Status { get; set; }

    /// <summary>
    /// When the person last signed in. Null for an invitation, and for anyone who has not signed in yet.
    /// </summary>
    [JsonPropertyName("lastSignInDate")]
    public DateTime? LastSignInDate { get; set; }

    /// <summary>
    /// The delegation which gives the access. Null for a CPH holder, whose access comes from the CPH record.
    /// </summary>
    [JsonPropertyName("delegationId")]
    public string? DelegationId { get; set; }

    /// <summary>
    /// The name of the person who sent the invitation. Null for a CPH holder.
    /// </summary>
    /// <example>Jane Farmer</example>
    [JsonPropertyName("invitedBy")]
    public string? InvitedBy { get; set; }

    /// <summary>
    /// When the invitation was sent. Null for a CPH holder.
    /// </summary>
    [JsonPropertyName("invitationSentDate")]
    public DateTime? InvitationSentDate { get; set; }

    /// <summary>
    /// When the invitation lapses, or lapsed, if not accepted. Null for a CPH holder.
    /// </summary>
    [JsonPropertyName("invitationExpiresDate")]
    public DateTime? InvitationExpiresDate { get; set; }
}

public static class PersonWithAccessRoles
{
    public const string CphHolder = "cph-holder";
}