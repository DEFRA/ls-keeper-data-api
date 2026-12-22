using KeeperData.Api.Setup;
using KeeperData.Application;
using KeeperData.Application.Commands.Delegations;
using KeeperData.Application.Queries.Delegations;
using KeeperData.Core.DTOs;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KeeperData.Api.Controllers;

/// <summary>Recipient invitation access using verified Defra ID identity.</summary>
[Authorize(Policy = "BasicOrBearer")]
[ApiController]
[Route("api/v2/delegations")]
[ApiExplorerSettings(GroupName = "v2")]
[Produces("application/json")]
public class InvitationsController(IRequestExecutor executor, IAuthenticationSchemeProvider schemes) : ControllerBase
{
    /// <summary>Retrieve an invitation using the verified recipient identity.</summary>
    /// <remarks>
    /// Requires service authentication and a signed Defra ID token in X-Defra-Id-Token.
    /// The API validates the token's signature, issuer, audience and expiry using discovery/JWKS.
    /// Recipient email is never accepted from a URL or request body.
    /// Missing and wrong-recipient invitations both return 404. This GET grants no access.
    /// </remarks>
    [HttpGet("{invitationId}")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    [ProducesResponseType(typeof(InvitationDetailsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> GetInvitation(string invitationId, CancellationToken cancellationToken)
    {
        var identity = await RecipientIdentity();
        if (identity.Error is not null) return identity.Error;

        var result = await executor.ExecuteQuery(
            new GetInvitationQuery(invitationId, identity.Email!), cancellationToken);
        return Ok(result);
    }
    /// <summary>Accept an invitation using the verified recipient identity.</summary>
    /// <remarks>
    /// Requires service authentication and a signed Defra ID token in X-Defra-Id-Token.
    /// Atomically activates the delegation for the verified recipient account and appends an audit entry.
    /// Retries by the same bound recipient are idempotent.
    /// </remarks>
    [HttpPost("{invitationId}/accept")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    [ProducesResponseType(typeof(DelegationDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> AcceptInvitation(string invitationId, CancellationToken cancellationToken)
    {
        var identity = await RecipientIdentity();
        if (identity.Error is not null) return identity.Error;
        return Ok(await executor.ExecuteCommand(new AcceptInvitationCommand(invitationId, identity.Subject!, identity.Email!), cancellationToken));
    }

    /// <summary>Decline an invitation using the verified recipient identity.</summary>
    /// <remarks>
    /// Requires service authentication and a signed Defra ID token in X-Defra-Id-Token.
    /// Atomically marks the invitation declined without granting access and appends an audit entry.
    /// Retries by the same bound recipient are idempotent.
    /// </remarks>
    [HttpPost("{invitationId}/decline")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    [ProducesResponseType(typeof(DelegationDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> DeclineInvitation(string invitationId, CancellationToken cancellationToken)
    {
        var identity = await RecipientIdentity();
        if (identity.Error is not null) return identity.Error;
        return Ok(await executor.ExecuteCommand(new DeclineInvitationCommand(invitationId, identity.Subject!, identity.Email!), cancellationToken));
    }

    /// <summary>List active delegations bound to the verified recipient identity.</summary>
    /// <remarks>
    /// Requires service authentication and a signed Defra ID token in X-Defra-Id-Token.
    /// Returns only active delegations bound to the verified subject account, enriched with business and holding names where available.
    /// </remarks>
    [HttpGet("mine")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    [ProducesResponseType(typeof(List<DelegationDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> MyDelegations(CancellationToken cancellationToken)
    {
        var identity = await RecipientIdentity();
        if (identity.Error is not null) return identity.Error;
        return Ok(await executor.ExecuteQuery(new GetMyDelegationsQuery(identity.Subject!), cancellationToken));
    }

    /// <summary>List invitations waiting for the verified recipient identity.</summary>
    /// <remarks>
    /// Requires service authentication and a signed Defra ID token in X-Defra-Id-Token.
    /// Returns only invitations sent to the verified email that are still open and not expired,
    /// enriched with business and holding names where available. This GET grants no access.
    /// </remarks>
    [HttpGet("mine/invitations")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    [ProducesResponseType(typeof(List<DelegationDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> MyInvitations(CancellationToken cancellationToken)
    {
        var identity = await RecipientIdentity();
        if (identity.Error is not null) return identity.Error;
        return Ok(await executor.ExecuteQuery(new GetMyInvitationsQuery(identity.Email!), cancellationToken));
    }

    private async Task<(string? Subject, string? Email, IActionResult? Error)> RecipientIdentity()
    {
        if (await schemes.GetSchemeAsync(InvitationAuthentication.Scheme) is null)
            return (null, null, StatusCode(StatusCodes.Status503ServiceUnavailable));
        var identity = await HttpContext.AuthenticateAsync(InvitationAuthentication.Scheme);
        var subject = identity.Principal?.FindFirst("sub")?.Value;
        var email = identity.Principal?.FindFirst("email")?.Value ?? identity.Principal?.FindFirst("emails")?.Value;
        return !identity.Succeeded || string.IsNullOrWhiteSpace(subject) || string.IsNullOrWhiteSpace(email)
            ? (null, null, Unauthorized()) : (subject, email, null);
    }

}