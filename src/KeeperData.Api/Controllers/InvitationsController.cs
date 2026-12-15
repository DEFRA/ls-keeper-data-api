using KeeperData.Api.Setup;
using KeeperData.Application;
using KeeperData.Application.Queries.Delegations;
using KeeperData.Core.DTOs;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KeeperData.Api.Controllers;

/// <summary>Read-only recipient invitation access (LKPR-423).</summary>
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
        if (await schemes.GetSchemeAsync(InvitationAuthentication.Scheme) is null)
            return StatusCode(StatusCodes.Status503ServiceUnavailable);

        var identity = await HttpContext.AuthenticateAsync(InvitationAuthentication.Scheme);
        var subject = identity.Principal?.FindFirst("sub")?.Value;
        var email = identity.Principal?.FindFirst("email")?.Value
            ?? identity.Principal?.FindFirst("emails")?.Value;
        if (!identity.Succeeded || string.IsNullOrWhiteSpace(subject) || string.IsNullOrWhiteSpace(email))
            return Unauthorized();

        var result = await executor.ExecuteQuery(
            new GetInvitationQuery(invitationId, email), cancellationToken);
        return Ok(result);
    }
}