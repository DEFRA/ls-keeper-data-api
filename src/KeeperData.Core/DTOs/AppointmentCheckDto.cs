using System.Text.Json.Serialization;

namespace KeeperData.Core.DTOs;

/// <summary>
/// Whether a person can be appointed to a business.
/// </summary>
public class AppointmentCheckDto
{
    [JsonPropertyName("eligible")]
    public bool Eligible { get; set; }

    /// <summary>
    /// Why not, if they cannot: self (the appointer themselves) or existing (they already have access to
    /// the business, or an invitation waiting).
    /// </summary>
    /// <example>existing</example>
    [JsonPropertyName("reason")]
    public string? Reason { get; set; }
}