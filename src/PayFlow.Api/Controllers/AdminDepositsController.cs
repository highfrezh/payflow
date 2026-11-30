using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PayFlow.Api.Contracts;
using PayFlow.Application.Transfers;

namespace PayFlow.Api.Controllers;

[Authorize(Roles = "Admin")]
[ApiController]
[Route("api/admin/deposits")]
public sealed class AdminDepositsController(DepositFundsHandler handler) : ControllerBase
{
    /// <summary>
    /// Simulates a funding deposit from the system reserve into a user wallet.
    /// Restricted to users with the Admin role.
    /// Requires an Idempotency-Key header to ensure safety against duplicate submission.
    /// </summary>
    [HttpPost]
    [ProducesResponseType<DepositResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<DepositResponse>> Deposit(
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
        [FromBody] DepositRequest request,
        CancellationToken cancellationToken)
    {
        var sub = User.FindFirst("sub")?.Value ?? User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (!Guid.TryParse(sub, out var adminUserId))
        {
            return Unauthorized();
        }

        var command = new DepositFundsCommand(
            adminUserId,
            request.DestinationWalletId,
            request.Amount,
            request.Currency,
            idempotencyKey ?? string.Empty);

        var result = await handler.HandleAsync(command, cancellationToken);

        return Ok(new DepositResponse(
            result.TransferId,
            result.DestinationWalletId,
            result.Amount,
            result.Currency,
            result.RecipientBalanceAfter,
            result.CreatedAt));
    }
}
