using Rasid.Domain.Tenancy;

namespace Rasid.Domain.Invoices;

public enum InvoiceStatus
{
    Draft,
    Issued,
    Cancelled,
}

/// <summary>
/// A sales invoice. A draft can be changed freely; issuing gives it a number and takes the stock;
/// cancelling puts the stock back. An issued or cancelled invoice is never edited.
/// </summary>
public sealed class Invoice : ITenantOwned
{
    public const int MaxLines = 100;
    public const int NumberMaxLength = 20;
    public const int CancelReasonMaxLength = 200;

    private readonly List<InvoiceLine> lines = [];

    private Invoice()
    {
    }

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }

    /// <summary>Null while a draft; <c>INV-2026-0001</c> once issued.</summary>
    public string? Number { get; private set; }

    /// <summary>Null for a walk-in sale; screens and the PDF then say "Cash customer".</summary>
    public Guid? CustomerId { get; private set; }

    public Guid WarehouseId { get; private set; }
    public InvoiceStatus Status { get; private set; }

    /// <summary>The company rate, refreshed on every draft change and fixed when issued.</summary>
    public decimal VatRate { get; private set; }

    public decimal Subtotal { get; private set; }
    public decimal Vat { get; private set; }
    public decimal Total { get; private set; }

    public Guid CreatedByUserId { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset? IssuedAtUtc { get; private set; }
    public Guid? IssuedByUserId { get; private set; }
    public DateTimeOffset? CancelledAtUtc { get; private set; }
    public Guid? CancelledByUserId { get; private set; }
    public string? CancelReason { get; private set; }
    public byte[] Version { get; private set; } = [];

    public IReadOnlyList<InvoiceLine> Lines => lines;

    public static Invoice CreateDraft(Guid? customerId, Guid warehouseId, IReadOnlyList<InvoiceLineInput> lines, decimal vatRate, Guid userId, DateTimeOffset now)
    {
        var invoice = new Invoice
        {
            Id = Guid.CreateVersion7(),
            Status = InvoiceStatus.Draft,
            CreatedByUserId = userId,
            CreatedAtUtc = now.ToUniversalTime(),
        };
        invoice.ChangeDraft(customerId, warehouseId, lines, vatRate);
        return invoice;
    }

    public void ChangeDraft(Guid? customerId, Guid warehouseId, IReadOnlyList<InvoiceLineInput> newLines, decimal vatRate)
    {
        EnsureStatus(InvoiceStatus.Draft);
        if (newLines.Count > MaxLines)
        {
            throw new ArgumentException($"An invoice has at most {MaxLines} lines.", nameof(newLines));
        }

        CustomerId = customerId;
        WarehouseId = warehouseId;
        VatRate = vatRate;
        lines.Clear();
        for (var i = 0; i < newLines.Count; i++)
        {
            lines.Add(InvoiceLine.Create(Id, i + 1, newLines[i], vatRate));
        }

        Sum();
    }

    /// <summary>The caller has already taken the stock in the same transaction and drawn the number.</summary>
    public void Issue(string number, decimal vatRate, Guid userId, DateTimeOffset now)
    {
        EnsureStatus(InvoiceStatus.Draft);
        if (lines.Count == 0)
        {
            throw new InvalidOperationException("An invoice needs at least one line to be issued.");
        }

        // The company rate may have changed since the draft was saved; the issued invoice uses today's rate.
        if (vatRate != VatRate)
        {
            VatRate = vatRate;
            lines.ForEach(l => l.Recalculate(vatRate));
            Sum();
        }

        Number = Text.Required(number, NumberMaxLength, nameof(number));
        Status = InvoiceStatus.Issued;
        IssuedAtUtc = now.ToUniversalTime();
        IssuedByUserId = userId;
    }

    /// <summary>The caller puts the stock back in the same transaction. The number stays used.</summary>
    public void Cancel(string reason, Guid userId, DateTimeOffset now)
    {
        EnsureStatus(InvoiceStatus.Issued);
        CancelReason = Text.Required(reason, CancelReasonMaxLength, nameof(reason));
        Status = InvoiceStatus.Cancelled;
        CancelledAtUtc = now.ToUniversalTime();
        CancelledByUserId = userId;
    }

    /// <summary>Quantity per item, for taking or returning stock in one statement per item.</summary>
    public IReadOnlyDictionary<Guid, decimal> QuantityByItem() =>
        lines.GroupBy(l => l.ItemId).ToDictionary(g => g.Key, g => g.Sum(l => l.Quantity));

    private void Sum()
    {
        // Totals are sums of the rounded lines, so the printed lines always add up to the printed total.
        Subtotal = lines.Sum(l => l.Net);
        Vat = lines.Sum(l => l.Vat);
        Total = lines.Sum(l => l.LineTotal);
    }

    private void EnsureStatus(InvoiceStatus expected)
    {
        if (Status != expected)
        {
            throw new InvoiceStateException(Status, expected);
        }
    }
}

public sealed class InvoiceStateException(InvoiceStatus actual, InvoiceStatus expected)
    : InvalidOperationException($"The invoice is {actual}; this needs it to be {expected}.")
{
    public InvoiceStatus Actual { get; } = actual;
}
