using System.Text.Json.Serialization;

namespace KeeperData.Api.Controllers.RequestDtos.Delegations;

/// <summary>The selected business. Acting identity is taken exclusively from the verified ID token.</summary>
public class WithdrawInvitationRequest
{
    [JsonPropertyName("businessId")]
    public string? BusinessId { get; set; }
}