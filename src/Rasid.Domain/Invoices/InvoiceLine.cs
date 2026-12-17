using Rasid.Domain.Items;

namespace Rasid.Domain.Invoices;

public sealed class InvoiceLine
{
    private InvoiceLine()
    {
    }

    public Guid Id { get; private set; }
    public Guid InvoiceId { get; private set; }

    /// <summary>1-based, the order the user typed the lines in.</summary>
    public int LineNo { get; private set; }

    public Guid ItemId { get; private set; }
    public decimal Quantity { get; private set; }

    /// <summary>VAT included, copied from the item and editable while the invoice is a draft.</summary>
    public decimal UnitPrice { get; private set; }

    public decimal LineTotal { get; private set; }
    public decimal Vat { get; private set; }
    public decimal Net { get; private set; }

    internal static InvoiceLine Create(Guid invoiceId, int lineNo, InvoiceLineInput input, decimal rate)
    {
        var line = new InvoiceLine
        {
            Id = Guid.CreateVersion7(),
            InvoiceId = invoiceId,
            LineNo = lineNo,
            ItemId = input.ItemId,
            Quantity = Amounts.Quantity(input.Quantity, Item.MaxQuantity, nameof(input.Quantity)),
            UnitPrice = Amounts.Money(input.UnitPrice, Item.MaxPrice, nameof(input.UnitPrice)),
        };
        line.Recalculate(rate);
        return line;
    }

    internal void Recalculate(decimal rate)
    {
        var amounts = Invoices.Vat.Split(Quantity, UnitPrice, rate);
        LineTotal = amounts.Total;
        Vat = amounts.Vat;
        Net = amounts.Net;
    }
}

public sealed record InvoiceLineInput(Guid ItemId, decimal Quantity, decimal UnitPrice);
