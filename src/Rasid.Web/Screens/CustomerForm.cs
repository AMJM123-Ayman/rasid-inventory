using System.ComponentModel.DataAnnotations;
using Rasid.Domain.Customers;

namespace Rasid.Web.Screens;

public sealed class CustomerForm
{
    [Display(Name = "CustomerName")]
    [Required(ErrorMessage = "Required")]
    [StringLength(Customer.NameMaxLength, ErrorMessage = "TooLong")]
    public string Name { get; set; } = "";

    [Display(Name = "Phone")]
    [StringLength(Customer.PhoneMaxLength, ErrorMessage = "TooLong")]
    public string? Phone { get; set; }

    [Display(Name = "TaxNumber")]
    [StringLength(Customer.TaxNumberMaxLength, ErrorMessage = "TooLong")]
    public string? TaxNumber { get; set; }

    [Display(Name = "Active")]
    public bool IsActive { get; set; } = true;

    public string? Version { get; set; }
}
