using KeeperData.Api.Controllers.RequestDtos.Delegations;
using KeeperData.Application;
using KeeperData.Application.Commands.Delegations;
using KeeperData.Application.Queries.Delegations;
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
    /// List the people who have, or have been invited to have, delegated access to a business.
    /// </summary>
    /// <remarks>
    /// The account must be the CPH holder of at least one of the business's holdings, as of their last logon.
    /// Gives the latest delegation for each person, in name order. An invitation which was not accepted in
    /// time has the status expired.
    /// </remarks>
    /// <param name="accountId">The user account asking.</param>
    /// <param name="businessId">The SAM customer number of the party which holds the CPHs.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <response code="200">The delegations, which may be none.</response>
    /// <response code="401">Access token is not set or invalid.</response>
    /// <response code="403">The account is not a CPH holder for the business.</response>
    /// <response code="422">The query failed validation.</response>
    /// <response code="500">The server encountered an unexpected error</response>
    [HttpGet]
    [ProducesResponseType(typeof(List<DelegationDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> GetDelegations(
        [FromQuery] string? accountId,
        [FromQuery] string? businessId,
        CancellationToken cancellationToken)
    {
        var result = await executor.ExecuteQuery(
            new GetDelegationsQuery(accountId ?? string.Empty, businessId ?? string.Empty), cancellationToken);

        return Ok(result);
    }

    /// <summary>
    /// List everyone who can act for a business, or has been invited to: its CPH holders and its delegates.
    /// </summary>
    /// <remarks>
    /// The account must be the CPH holder of at least one of the business's holdings, as of their last logon.
    /// CPH holders are listed only once they have signed in, which creates their account. Each delegate is
    /// listed once, by their latest delegation, unless it has ended. People are in role order (CPH holders
    /// first), then name order. lastSignInDate is given for CPH holders and active delegates who have signed in.
    /// </remarks>
    /// <param name="accountId">The user account asking.</param>
    /// <param name="businessId">The SAM customer number of the party which holds the CPHs.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <response code="200">The people, which include the account asking.</response>
    /// <response code="401">Access token is not set or invalid.</response>
    /// <response code="403">The account is not a CPH holder for the business.</response>
    /// <response code="422">The query failed validation.</response>
    /// <response code="500">The server encountered an unexpected error</response>
    [HttpGet("people")]
    [ProducesResponseType(typeof(List<PersonWithAccessDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> GetPeopleWithAccess(
        [FromQuery] string? accountId,
        [FromQuery] string? businessId,
        CancellationToken cancellationToken)
    {
        var result = await executor.ExecuteQuery(
            new GetPeopleWithAccessQuery(accountId ?? string.Empty, businessId ?? string.Empty), cancellationToken);

        return Ok(result);
    }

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