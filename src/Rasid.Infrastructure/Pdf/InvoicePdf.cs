using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using Rasid.Application.Invoices;
using Rasid.Domain.Invoices;

namespace Rasid.Infrastructure.Pdf;

/// <summary>Words printed on the invoice, already in the company's language.</summary>
public sealed record InvoicePdfText(
    string Title,
    string Number,
    string Date,
    string Customer,
    string CashCustomer,
    string TaxNumber,
    string Warehouse,
    string Item,
    string Quantity,
    string UnitPrice,
    string LineTotal,
    string Subtotal,
    string Vat,
    string Total,
    string PricesIncludeVat,
    string Cancelled,
    string Page);

public sealed record InvoicePdfModel(
    InvoiceDto Invoice,
    string CompanyName,
    bool RightToLeft,
    string Currency,
    string IssuedAt,
    Func<InvoiceLineDto, string> ItemName,
    Func<decimal, string> Money,
    Func<InvoiceLineDto, string> Quantity,
    InvoicePdfText Text);

public static class InvoicePdf
{
    private const string Ink = "#101828";
    private const string Muted = "#667085";
    private const string Line = "#E6E8EC";
    private const string Wash = "#F6F7F9";
    private const string Brand = "#4F46E5";
    private const string Danger = "#B42318";

    public static byte[] Render(InvoicePdfModel m)
    {
        var invoice = m.Invoice;
        if (invoice.Status == InvoiceStatus.Draft || invoice.Number is null)
        {
            // A draft has no number and can still change; printing it would look like a real invoice.
            throw new InvalidOperationException("Only an issued or cancelled invoice is printed.");
        }

        return Document.Create(doc => doc.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.Margin(36);
            page.DefaultTextStyle(t => t.FontFamily(PdfSetup.Latin, PdfSetup.Arabic).FontSize(10).FontColor(Ink));
            if (m.RightToLeft)
            {
                page.ContentFromRightToLeft();
            }

            page.Header().Column(head =>
            {
                head.Item().Row(row =>
                {
                    row.RelativeItem().Column(c =>
                    {
                        c.Item().Text(m.CompanyName).FontSize(16).Bold();
                        c.Item().PaddingTop(2).Text(m.Text.Title).FontSize(11).FontColor(Muted);
                    });
                    row.ConstantItem(190).AlignRight().Column(c =>
                    {
                        c.Item().AlignRight().Text(invoice.Number).FontSize(16).Bold().FontColor(Brand);
                        c.Item().AlignRight().Element(e => Labeled(e, m.Text.Date, m.IssuedAt, Muted));
                    });
                });
                if (invoice.Status == InvoiceStatus.Cancelled)
                {
                    head.Item().PaddingTop(10).Border(1).BorderColor(Danger).Padding(6)
                        .Text($"{m.Text.Cancelled}: {invoice.CancelReason}").FontColor(Danger).Bold();
                }

                head.Item().PaddingTop(14).LineHorizontal(1).LineColor(Line);
            });

            page.Content().PaddingTop(14).Column(body =>
            {
                body.Spacing(14);
                body.Item().Background(Wash).Padding(10).Row(row =>
                {
                    row.RelativeItem().Column(c =>
                    {
                        c.Item().Text(m.Text.Customer).FontColor(Muted).FontSize(9);
                        c.Item().Text(invoice.CustomerName ?? m.Text.CashCustomer).Bold();
                        if (invoice.CustomerPhone is not null)
                        {
                            c.Item().Row(r => r.AutoItem().ContentFromLeftToRight().Text(invoice.CustomerPhone));
                        }

                        if (invoice.CustomerTaxNumber is not null)
                        {
                            c.Item().Element(e => Labeled(e, m.Text.TaxNumber, invoice.CustomerTaxNumber, Ink));
                        }
                    });
                    row.RelativeItem().Column(c =>
                    {
                        c.Item().Text(m.Text.Warehouse).FontColor(Muted).FontSize(9);
                        c.Item().Text(invoice.WarehouseName);
                    });
                });

                body.Item().Table(table =>
                {
                    table.ColumnsDefinition(cols =>
                    {
                        cols.ConstantColumn(24);
                        cols.RelativeColumn(4);
                        cols.RelativeColumn(1.4f);
                        cols.RelativeColumn(1.6f);
                        cols.RelativeColumn(1.6f);
                    });
                    table.Header(h =>
                    {
                        foreach (var (label, end) in new[] { ("#", false), (m.Text.Item, false), (m.Text.Quantity, true), (m.Text.UnitPrice, true), (m.Text.LineTotal, true) })
                        {
                            var cell = h.Cell().BorderBottom(1).BorderColor(Line).PaddingVertical(6).PaddingHorizontal(4);
                            (end ? cell.AlignRight() : cell).Text(label).FontColor(Muted).FontSize(9).Bold();
                        }
                    });
                    foreach (var line in invoice.Lines)
                    {
                        table.Cell().Element(Cell).Text(line.LineNo.ToString(System.Globalization.CultureInfo.InvariantCulture)).FontColor(Muted);
                        table.Cell().Element(Cell).Column(c =>
                        {
                            c.Item().Text(m.ItemName(line));
                            c.Item().Text(line.Sku).FontColor(Muted).FontSize(8);
                        });
                        table.Cell().Element(Cell).AlignRight().Text(m.Quantity(line));
                        table.Cell().Element(Cell).AlignRight().Text(m.Money(line.UnitPrice));
                        table.Cell().Element(Cell).AlignRight().Text(m.Money(line.LineTotal)).Bold();
                    }
                });

                body.Item().AlignRight().Width(240).Column(t =>
                {
                    t.Spacing(4);
                    Total(t, m.Text.Subtotal, m.Money(invoice.Subtotal), false);
                    Total(t, m.Text.Vat, m.Money(invoice.Vat), false);
                    t.Item().LineHorizontal(1).LineColor(Line);
                    Total(t, m.Text.Total, $"{m.Money(invoice.Total)} {m.Currency}".TrimEnd(), true);
                    t.Item().Text(m.Text.PricesIncludeVat).FontColor(Muted).FontSize(8);
                });
            });

            page.Footer().AlignCenter().Text(t =>
            {
                t.Span($"{m.Text.Page} ").FontColor(Muted).FontSize(8);
                t.CurrentPageNumber().FontColor(Muted).FontSize(8);
                t.Span(" / ").FontColor(Muted).FontSize(8);
                t.TotalPages().FontColor(Muted).FontSize(8);
            });
        })).GeneratePdf();
    }

    /// <summary>
    /// "Label: value" with the value in its own left-to-right box. Built as one string, the bidi rules
    /// turned 123-456-789 into 789-456-123 and 2026-12-17 into 2026-17-12 on an Arabic page.
    /// </summary>
    private static void Labeled(IContainer container, string label, string value, string color) =>
        container.Row(row =>
        {
            row.Spacing(4);
            row.AutoItem().Text($"{label}:").FontColor(color);
            row.AutoItem().ContentFromLeftToRight().Text(value).FontColor(color);
        });

    private static IContainer Cell(IContainer c) =>
        c.BorderBottom(1).BorderColor(Line).PaddingVertical(6).PaddingHorizontal(4);

    private static void Total(ColumnDescriptor column, string label, string value, bool grand) =>
        column.Item().Row(row =>
        {
            var l = row.RelativeItem().Text(label);
            var v = row.AutoItem().Text(value);
            if (grand)
            {
                l.Bold().FontSize(12);
                v.Bold().FontSize(12);
            }
            else
            {
                l.FontColor(Muted);
            }
        });
}
