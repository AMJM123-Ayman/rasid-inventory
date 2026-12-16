using System.ComponentModel.DataAnnotations;
using Rasid.Domain.Tenancy;

namespace Rasid.Web.Api.Auth;

public sealed record SignUpRequest(
    [Required, StringLength(Tenant.NameMaxLength)] string CompanyName,
    [Required] Country? Country,
    [Required, EmailAddress, StringLength(256)] string Email,
    [Required, StringLength(128)] string Password,
    [Required, RegularExpression("^(ar|en)$")] string Language);

public sealed record TokenRequest(
    [Required, StringLength(256)] string Email,
    [Required, StringLength(128)] string Password);

public sealed record AccessTokenResponse(string AccessToken, DateTimeOffset ExpiresAtUtc);

public sealed record MeResponse(Guid UserId, Guid TenantId, string Role);
