using System.Text.Json.Serialization;

namespace KeeperData.Api.Controllers.RequestDtos.Delegations;

/// <summary>
/// An invitation for a person to be a delegate or a keeper administrator.
/// </summary>
public class CreateDelegationRequest
{
    /// <summary>
    /// The id of the user account giving the access.
    /// </summary>
    [JsonPropertyName("delegatorAccountId")]
    public string? DelegatorAccountId { get; set; }

    /// <summary>
    /// The SAM customer number of the party which holds the CPHs.
    /// </summary>
    /// <example>C1000001</example>
    [JsonPropertyName("businessId")]
    public string? BusinessId { get; set; }

    /// <example>Tom Brown</example>
    [JsonPropertyName("delegateName")]
    public string? DelegateName { get; set; }

    /// <example>tom.brown@example.com</example>
    [JsonPropertyName("delegateEmail")]
    public string? DelegateEmail { get; set; }

    /// <summary>
    /// delegate (the default) or keeper-administrator.
    /// </summary>
    /// <example>delegate</example>
    [JsonPropertyName("role")]
    public string? Role { get; set; }

    /// <summary>
    /// The holdings to give access to.
    /// </summary>
    [JsonPropertyName("cphNumbers")]
    public List<string>? CphNumbers { get; set; }
}