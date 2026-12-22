using System.Text.Json.Serialization;

namespace KeeperData.Api.Controllers.RequestDtos.Delegations;

/// <summary>
/// A new role for a person on some of their holdings.
/// </summary>
public class ChangeDelegationRoleRequest
{
    /// <summary>
    /// The id of the user account making the change.
    /// </summary>
    [JsonPropertyName("actorAccountId")]
    public string? ActorAccountId { get; set; }

    /// <summary>
    /// The holdings to change the role on. Only one when the role is delegate.
    /// </summary>
    [JsonPropertyName("cphNumbers")]
    public List<string>? CphNumbers { get; set; }

    /// <summary>
    /// The new role: keeper-administrator or delegate.
    /// </summary>
    /// <example>keeper-administrator</example>
    [JsonPropertyName("role")]
    public string? Role { get; set; }
}