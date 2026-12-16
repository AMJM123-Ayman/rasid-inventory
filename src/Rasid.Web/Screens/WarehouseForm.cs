using System.ComponentModel.DataAnnotations;
using Rasid.Domain.Warehouses;

namespace Rasid.Web.Screens;

public sealed class WarehouseForm
{
    [Display(Name = "Code")]
    [Required(ErrorMessage = "Required")]
    [StringLength(Warehouse.CodeMaxLength, ErrorMessage = "TooLong")]
    public string Code { get; set; } = "";

    [Display(Name = "Name")]
    [Required(ErrorMessage = "Required")]
    [StringLength(Warehouse.NameMaxLength, ErrorMessage = "TooLong")]
    public string Name { get; set; } = "";

    [Display(Name = "Active")]
    public bool IsActive { get; set; } = true;

    /// <summary>The row version the user started from, so a save over someone else's newer edit is refused.</summary>
    public string? Version { get; set; }
}
