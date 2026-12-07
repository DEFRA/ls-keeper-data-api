using KeeperData.Api.Controllers.RequestDtos.Delegations;
using KeeperData.Application;
using KeeperData.Application.Commands.Delegations;
using KeeperData.Core.DTOs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KeeperData.Api.Controllers;

/// <summary>
/// Operations related to delegated access to holdings.
/// </summary>
[Authorize(Policy = "BasicOrBearer")]
[ApiController]
[Route("api/v2/delegations")]
[ApiExplorerSettings(GroupName = "v2")]
[Produces("application/json")]
[Tags("delegations")]
public class DelegationsController(IRequestExecutor executor) : ControllerBase
{
    /// <summary>
    /// Invite a person to be a delegate.
    /// </summary>
    /// <remarks>
    /// The delegator must be the CPH holder, for the business, of every holding listed, as of their last
    /// logon. The invitation grants no access and lapses after 7 days. It is recorded in the delegation's
    /// audit trail. No email is sent.
    /// </remarks>
    /// <param name="request">The invitation.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <response code="201">Created - The invitation was recorded.</response>
    /// <response code="400">The delegator tried to appoint themselves.</response>
    /// <response code="401">Access token is not set or invalid.</response>
    /// <response code="403">The delegator is not the CPH holder for every holding listed.</response>
    /// <response code="409">The person already has access to the business, or an invitation waiting.</response>
    /// <response code="422">The request body failed validation.</response>
    /// <response code="500">The server encountered an unexpected error</response>
    [HttpPost]
    [ProducesResponseType(typeof(DelegationDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> CreateDelegation([FromBody] CreateDelegationRequest request, CancellationToken cancellationToken)
    {
        var result = await executor.ExecuteCommand(new CreateDelegationCommand(
            DelegatorAccountId: request.DelegatorAccountId ?? string.Empty,
            BusinessId: request.BusinessId ?? string.Empty,
            DelegateName: request.DelegateName?.Trim() ?? string.Empty,
            DelegateEmail: request.DelegateEmail?.Trim() ?? string.Empty,
            CphNumbers: request.CphNumbers ?? []), cancellationToken);

        return StatusCode(StatusCodes.Status201Created, result);
    }
}