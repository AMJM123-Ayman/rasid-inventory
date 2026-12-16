using System.ComponentModel.DataAnnotations;
using Rasid.Domain.Items;
using Rasid.Web.Infrastructure;

namespace Rasid.Web.Screens;

public sealed class ItemForm
{
    [Display(Name = "Sku")]
    [Required(ErrorMessage = "Required")]
    [StringLength(Item.SkuMaxLength, ErrorMessage = "TooLong")]
    public string Sku { get; set; } = "";

    [Display(Name = "NameAr")]
    [Required(ErrorMessage = "Required")]
    [StringLength(Item.NameMaxLength, ErrorMessage = "TooLong")]
    public string NameAr { get; set; } = "";

    [Display(Name = "NameEn")]
    [StringLength(Item.NameMaxLength, ErrorMessage = "TooLong")]
    public string? NameEn { get; set; }

    [Display(Name = "Unit")]
    [Required(ErrorMessage = "Required")]
    public Unit? Unit { get; set; } = Domain.Items.Unit.Piece;

    [Display(Name = "SalePrice")]
    [Required(ErrorMessage = "Required")]
    [Range(typeof(decimal), "0", "100000000", ErrorMessage = "OutOfRange")]
    [MaxDecimals(2, ErrorMessage = "TwoDecimals")]
    public decimal? SalePrice { get; set; }

    [Display(Name = "ReorderLevel")]
    [Required(ErrorMessage = "Required")]
    [Range(typeof(decimal), "0", "1000000000", ErrorMessage = "OutOfRange")]
    [MaxDecimals(3, ErrorMessage = "ThreeDecimals")]
    public decimal? ReorderLevel { get; set; } = 0;

    [Display(Name = "Active")]
    public bool IsActive { get; set; } = true;

    public string? Version { get; set; }
}
