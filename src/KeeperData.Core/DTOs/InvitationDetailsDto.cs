namespace KeeperData.Core.DTOs;

/// <summary>Recipient-facing invitation details. Reading these grants no access.</summary>
public sealed record InvitationDetailsDto(
    DelegationDto Invitation,
    string? BusinessName,
    IReadOnlyList<InvitationHoldingDto> Holdings);

public sealed record InvitationHoldingDto(string CphNumber, string? Name);