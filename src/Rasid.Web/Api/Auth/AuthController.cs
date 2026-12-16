using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Rasid.Application.Abstractions;
using Rasid.Infrastructure.Identity;
using Rasid.Web.Infrastructure;

namespace Rasid.Web.Api.Auth;

[ApiController]
[Route("api/v1/auth")]
public sealed class AuthController(AccountService accounts, TokenService tokens) : ControllerBase
{
    [HttpPost("signup")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimits.Auth)]
    public async Task<IActionResult> SignUp(SignUpRequest request, CancellationToken ct)
    {
        var result = await accounts.SignUpAsync(
            new SignUp(request.CompanyName, request.Country!.Value, request.Email, request.Password, request.Language), ct);

        return result switch
        {
            SignUpResult.Created created => Created("/api/v1/auth/me", ToResponse(created.User)),
            SignUpResult.EmailTaken => Problem(statusCode: StatusCodes.Status409Conflict, title: "Email already registered",
                detail: "An account with this email already exists. Sign in instead."),
            SignUpResult.Invalid invalid => ValidationProblem(ToModelState(invalid.Errors)),
            _ => throw new InvalidOperationException("Unknown sign-up result."),
        };
    }

    [HttpPost("token")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimits.Auth)]
    public async Task<IActionResult> Token(TokenRequest request, CancellationToken ct)
    {
        var user = await accounts.SignInAsync(request.Email, request.Password, ct);

        // One answer for unknown email, wrong password and lock-out, so the endpoint cannot be used to find accounts.
        return user is null
            ? Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Sign-in failed", detail: "Email or password is incorrect.")
            : Ok(ToResponse(user));
    }

    [HttpGet("me")]
    [Authorize]
    public MeResponse Me([FromServices] ICurrentTenant current) =>
        new(current.UserId, current.TenantId, current.Role.ToString());

    private AccessTokenResponse ToResponse(SignedInUser user)
    {
        var token = tokens.Issue(user.UserId, user.TenantId, user.Role);
        return new(token.Value, token.ExpiresAtUtc);
    }

    private static Microsoft.AspNetCore.Mvc.ModelBinding.ModelStateDictionary ToModelState(IReadOnlyDictionary<string, string[]> errors)
    {
        var state = new Microsoft.AspNetCore.Mvc.ModelBinding.ModelStateDictionary();
        foreach (var (field, messages) in errors)
        {
            foreach (var message in messages)
            {
                state.AddModelError(field, message);
            }
        }

        return state;
    }
}
