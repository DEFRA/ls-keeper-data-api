using System.Text.Json.Serialization;

namespace KeeperData.Api.Controllers.RequestDtos.Delegations;

/// <summary>
/// A person someone wants to appoint to a business.
/// </summary>
public class CheckAppointmentRequest
{
    /// <summary>
    /// The id of the user account making the appointment.
    /// </summary>
    [JsonPropertyName("appointerAccountId")]
    public string? AppointerAccountId { get; set; }

    /// <summary>
    /// The SAM customer number of the party which holds the CPHs.
    /// </summary>
    /// <example>C1000001</example>
    [JsonPropertyName("businessId")]
    public string? BusinessId { get; set; }

    /// <example>Tom Brown</example>
    [JsonPropertyName("name")]
    public string? Name { get; set; }

    /// <example>tom.brown@example.com</example>
    [JsonPropertyName("email")]
    public string? Email { get; set; }

    /// <summary>
    /// delegate or keeper-administrator.
    /// </summary>
    /// <example>keeper-administrator</example>
    [JsonPropertyName("role")]
    public string? Role { get; set; }
}