using System.ComponentModel.DataAnnotations;
using Rasid.Domain.Invoices;
using Rasid.Web.Infrastructure;

namespace Rasid.Web.Screens;

public sealed class InvoiceForm
{
    /// <summary>Empty for a walk-in sale.</summary>
    [Display(Name = "Customer")]
    public Guid? CustomerId { get; set; }

    [Display(Name = "Warehouse")]
    [Required(ErrorMessage = "Required")]
    public Guid? WarehouseId { get; set; }

    public List<InvoiceLineForm> Lines { get; set; } = [];

    public string? Version { get; set; }

    /// <summary>Lines the user started filling in. Fully blank rows are spare rows, not mistakes.</summary>
    public IEnumerable<(InvoiceLineForm Line, int Index)> UsedLines() =>
        Lines.Select((l, i) => (l, i)).Where(x => !x.l.IsBlank);
}

public sealed class InvoiceLineForm
{
    [Display(Name = "Item")]
    public Guid? ItemId { get; set; }

    [Display(Name = "Quantity")]
    [Range(typeof(decimal), "0.001", "1000000000", ErrorMessage = "OutOfRange")]
    [MaxDecimals(3, ErrorMessage = "ThreeDecimals")]
    public decimal? Quantity { get; set; }

    /// <summary>VAT included. Left empty, the item's sale price is used.</summary>
    [Display(Name = "UnitPrice")]
    [Range(typeof(decimal), "0", "100000000", ErrorMessage = "OutOfRange")]
    [MaxDecimals(2, ErrorMessage = "TwoDecimals")]
    public decimal? UnitPrice { get; set; }

    public bool IsBlank => ItemId is null && Quantity is null && UnitPrice is null;
}

public sealed class CancelInvoiceForm
{
    [Display(Name = "CancelReason")]
    [Required(ErrorMessage = "Required")]
    [StringLength(Invoice.CancelReasonMaxLength, ErrorMessage = "TooLong")]
    public string Reason { get; set; } = "";

    public string? Version { get; set; }
}
