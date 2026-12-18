using System.ComponentModel.DataAnnotations;
using Rasid.Domain.Invitations;
using Rasid.Domain.Tenancy;
using Rasid.Web.Infrastructure;

namespace Rasid.Web.Screens;

public sealed class InviteForm
{
    [Display(Name = "Email")]
    [Required(ErrorMessage = "Required")]
    [EmailAddress(ErrorMessage = "EmailInvalid")]
    [StringLength(Invitation.EmailMaxLength, ErrorMessage = "TooLong")]
    public string Email { get; set; } = "";

    [Display(Name = "Role")]
    [Required(ErrorMessage = "Required")]
    public Role? Role { get; set; }
}

public sealed class CompanyForm
{
    [Display(Name = "CompanyName")]
    [Required(ErrorMessage = "Required")]
    [StringLength(Tenant.NameMaxLength, ErrorMessage = "TooLong")]
    public string Name { get; set; } = "";

    [Display(Name = "VatRate")]
    [Range(typeof(decimal), "0", "99.99", ErrorMessage = "VatRateRange")]
    [MaxDecimals(2, ErrorMessage = "TwoDecimals")]
    public decimal VatRate { get; set; }

    [Display(Name = "DefaultLanguage")]
    [Required(ErrorMessage = "Required")]
    [RegularExpression("^(ar|en)$", ErrorMessage = "NotValidValue")]
    public string DefaultLanguage { get; set; } = "ar";
}
