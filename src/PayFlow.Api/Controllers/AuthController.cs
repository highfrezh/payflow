using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PayFlow.Api.Contracts;
using PayFlow.Application.Auth;

namespace PayFlow.Api.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class AuthController(RegisterUserHandler register, LoginHandler login) : ControllerBase
{
    /// <summary>Creates an account.</summary>
    [HttpPost("register")]
    [ProducesResponseType<RegisterResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Register(RegisterRequest request, CancellationToken cancellationToken)
    {
        var user = await register.HandleAsync(new RegisterUserCommand(request.Email, request.Password), cancellationToken);

        return StatusCode(StatusCodes.Status201Created, new RegisterResponse(user.Id, user.Email));
    }

    /// <summary>Signs in and returns a short-lived access token.</summary>
    [HttpPost("login")]
    [ProducesResponseType<LoginResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<LoginResponse>> Login(LoginRequest request, CancellationToken cancellationToken)
    {
        var result = await login.HandleAsync(new LoginCommand(request.Email, request.Password), cancellationToken);

        return Ok(new LoginResponse(result.AccessToken, "Bearer", result.ExpiresAt));
    }

    /// <summary>Shows who the token belongs to. A quick way to check that authentication works.</summary>
    [Authorize]
    [HttpGet("me")]
    [ProducesResponseType<MeResponse>(StatusCodes.Status200OK)]
    public ActionResult<MeResponse> Me()
    {
        var roles = User.FindAll("role").Select(claim => claim.Value).ToList();

        return Ok(new MeResponse(User.FindFirst("sub")?.Value, User.FindFirst("email")?.Value, roles));
    }
}