using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PayFlow.Api.Contracts;
using PayFlow.Application.Transfers;

namespace PayFlow.Api.Controllers;

[Authorize]
[ApiController]
[Route("api/transfers")]
public sealed class TransfersController(TransferFundsHandler handler) : ControllerBase
{
    /// <summary>
    /// Transfers funds from the authenticated user's wallet to a recipient wallet.
    /// Requires an Idempotency-Key header to ensure requests are safe to retry.
    /// </summary>
    [HttpPost]
    [ProducesResponseType<TransferResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<TransferResponse>> Transfer(
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
        [FromBody] TransferRequest request,
        CancellationToken cancellationToken)
    {
        var sub = User.FindFirst("sub")?.Value ?? User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (!Guid.TryParse(sub, out var userId))
        {
            return Unauthorized();
        }

        var command = new TransferFundsCommand(
            userId,
            request.DestinationWalletId,
            request.Amount,
            request.Currency,
            idempotencyKey ?? string.Empty);

        var result = await handler.HandleAsync(command, cancellationToken);

        return Ok(new TransferResponse(
            result.TransferId,
            result.Amount,
            result.Currency,
            result.SenderBalanceAfter,
            result.CreatedAt));
    }
}
