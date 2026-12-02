using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PayFlow.Api.Contracts;
using PayFlow.Application.Common;
using PayFlow.Application.Wallets;

namespace PayFlow.Api.Controllers;

[Authorize]
[ApiController]
[Route("api/wallets")]
public sealed class WalletsController(
    CreateWalletHandler createWallet,
    GetWalletBalanceHandler getBalance,
    GetWalletHistoryHandler getHistory) : ControllerBase
{
    /// <summary>Creates a new wallet for the authenticated user.</summary>
    [HttpPost]
    [ProducesResponseType<WalletResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CreateWallet(
        [FromBody] CreateWalletRequest? request,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        var currency = string.IsNullOrWhiteSpace(request?.Currency) ? "NGN" : request.Currency;
        var result = await createWallet.HandleAsync(new CreateWalletCommand(userId, currency), cancellationToken);

        return StatusCode(StatusCodes.Status201Created, new WalletResponse(
            result.WalletId,
            result.UserId,
            result.Currency,
            result.Balance));
    }

    /// <summary>Gets the current wallet balance for the authenticated user.</summary>
    [HttpGet("me")]
    [ProducesResponseType<WalletResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<WalletResponse>> GetMyWallet(CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        var result = await getBalance.HandleAsync(new GetWalletBalanceQuery(userId), cancellationToken);

        Response.Headers["X-Cache"] = result.FromCache ? "HIT" : "MISS";

        return Ok(new WalletResponse(
            result.WalletId,
            result.UserId,
            result.Currency,
            result.Balance));
    }

    /// <summary>Returns paged transaction ledger history for the authenticated user's wallet.</summary>
    [HttpGet("me/history")]
    [ProducesResponseType<PagedResult<WalletStatementEntry>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PagedResult<WalletStatementEntry>>> GetMyHistory(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        var result = await getHistory.HandleAsync(
            new GetWalletHistoryQuery(userId, page, pageSize),
            cancellationToken);

        return Ok(result);
    }

    private bool TryGetUserId(out Guid userId)
    {
        var sub = User.FindFirst("sub")?.Value ?? User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        return Guid.TryParse(sub, out userId);
    }
}
