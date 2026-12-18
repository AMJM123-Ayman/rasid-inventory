using System.ComponentModel.DataAnnotations;
using Rasid.Domain.Tenancy;

namespace Rasid.Web.Screens;

public sealed class SignInForm
{
    [Display(Name = "Email")]
    [Required(ErrorMessage = "Required")]
    [EmailAddress(ErrorMessage = "EmailInvalid")]
    public string Email { get; set; } = "";

    [Display(Name = "Password")]
    [Required(ErrorMessage = "Required")]
    [DataType(DataType.Password)]
    public string Password { get; set; } = "";

    public string? ReturnUrl { get; set; }
}

public sealed class SignUpForm
{
    [Display(Name = "CompanyName")]
    [Required(ErrorMessage = "Required")]
    [StringLength(Tenant.NameMaxLength, ErrorMessage = "TooLong")]
    public string CompanyName { get; set; } = "";

    [Display(Name = "Country")]
    [Required(ErrorMessage = "Required")]
    public Country? Country { get; set; }

    [Display(Name = "Email")]
    [Required(ErrorMessage = "Required")]
    [EmailAddress(ErrorMessage = "EmailInvalid")]
    [StringLength(256, ErrorMessage = "TooLong")]
    public string Email { get; set; } = "";

    [Display(Name = "Password")]
    [Required(ErrorMessage = "Required")]
    [DataType(DataType.Password)]
    public string Password { get; set; } = "";
}

public sealed class AcceptInvitationForm
{
    [Required(ErrorMessage = "Required")]
    [StringLength(64, ErrorMessage = "TooLong")]
    public string Token { get; set; } = "";

    [Display(Name = "Password")]
    [Required(ErrorMessage = "Required")]
    [DataType(DataType.Password)]
    [StringLength(128, ErrorMessage = "TooLong")]
    public string Password { get; set; } = "";
}
