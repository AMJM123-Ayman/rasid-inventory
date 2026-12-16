using System.ComponentModel.DataAnnotations;
using Rasid.Domain.Stock;
using Rasid.Web.Infrastructure;

namespace Rasid.Web.Screens;

/// <summary>Receipt or issue.</summary>
public sealed class MoveForm
{
    [Display(Name = "Warehouse")]
    [Required(ErrorMessage = "Required")]
    public Guid? WarehouseId { get; set; }

    [Display(Name = "Item")]
    [Required(ErrorMessage = "Required")]
    public Guid? ItemId { get; set; }

    [Display(Name = "Quantity")]
    [Required(ErrorMessage = "Required")]
    [Range(typeof(decimal), "0.001", "1000000000", ErrorMessage = "OutOfRange")]
    [MaxDecimals(3, ErrorMessage = "ThreeDecimals")]
    public decimal? Quantity { get; set; }

    [Display(Name = "Reference")]
    [StringLength(StockMovement.ReferenceMaxLength, ErrorMessage = "TooLong")]
    public string? Reference { get; set; }
}

public sealed class TransferForm
{
    [Display(Name = "FromWarehouse")]
    [Required(ErrorMessage = "Required")]
    public Guid? FromWarehouseId { get; set; }

    [Display(Name = "ToWarehouse")]
    [Required(ErrorMessage = "Required")]
    public Guid? ToWarehouseId { get; set; }

    [Display(Name = "Item")]
    [Required(ErrorMessage = "Required")]
    public Guid? ItemId { get; set; }

    [Display(Name = "Quantity")]
    [Required(ErrorMessage = "Required")]
    [Range(typeof(decimal), "0.001", "1000000000", ErrorMessage = "OutOfRange")]
    [MaxDecimals(3, ErrorMessage = "ThreeDecimals")]
    public decimal? Quantity { get; set; }

    [Display(Name = "Reference")]
    [StringLength(StockMovement.ReferenceMaxLength, ErrorMessage = "TooLong")]
    public string? Reference { get; set; }
}

public sealed class AdjustForm
{
    [Display(Name = "Warehouse")]
    [Required(ErrorMessage = "Required")]
    public Guid? WarehouseId { get; set; }

    [Display(Name = "Item")]
    [Required(ErrorMessage = "Required")]
    public Guid? ItemId { get; set; }

    [Display(Name = "CountedQuantity")]
    [Required(ErrorMessage = "Required")]
    [Range(typeof(decimal), "0", "1000000000", ErrorMessage = "OutOfRange")]
    [MaxDecimals(3, ErrorMessage = "ThreeDecimals")]
    public decimal? Counted { get; set; }

    /// <summary>The balance shown when the form opened. A sale in between makes the count out of date.</summary>
    public decimal Seen { get; set; }

    [Display(Name = "Reason")]
    [Required(ErrorMessage = "Required")]
    [StringLength(StockMovement.ReferenceMaxLength, ErrorMessage = "TooLong")]
    public string? Reason { get; set; }
}
