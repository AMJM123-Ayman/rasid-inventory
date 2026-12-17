using System.Globalization;
using Microsoft.Extensions.Localization;
using Rasid.Application.Invoices;
using Rasid.Infrastructure.Pdf;
using Rasid.Web.Infrastructure;

namespace Rasid.Web.Screens;

/// <summary>Fills the printed invoice with words and numbers in the company's language.</summary>
public static class InvoicePdfs
{
    public static byte[] Render(InvoiceDto invoice, CompanyHeader company, IStringLocalizer<SharedResource> text)
    {
        var language = company.Language == Localization.English ? Localization.English : Localization.Arabic;
        var screenCulture = CultureInfo.CurrentUICulture;
        InvoicePdfText words;
        string currency;
        try
        {
            // The localizer reads the current UI culture, so switch it only while the words are read.
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
            words = new InvoicePdfText(
                Title: text["Invoice"],
                Number: text["InvoiceNumber"],
                Date: text["Date"],
                Customer: text["Customer"],
                CashCustomer: text["CashCustomer"],
                TaxNumber: text["TaxNumber"],
                Warehouse: text["Warehouse"],
                Item: text["Item"],
                Quantity: text["Quantity"],
                UnitPrice: text["UnitPriceWithVat"],
                LineTotal: text["LineTotal"],
                Subtotal: text["Subtotal"],
                Vat: text["VatAt", Show.Quantity(invoice.VatRate)],
                Total: text["Total"],
                PricesIncludeVat: text["PricesIncludeVat"],
                Cancelled: text["StatusCancelled"],
                Page: text["Page"]);
            currency = text[Show.CurrencyKey(company.Currency)];
        }
        finally
        {
            CultureInfo.CurrentUICulture = screenCulture;
        }

        var model = new InvoicePdfModel(
            invoice,
            company.Name,
            RightToLeft: language == Localization.Arabic,
            currency,
            Show.Time(invoice.IssuedAtUtc ?? invoice.CreatedAtUtc, company.TimeZone),
            line => language == Localization.English ? line.NameEn ?? line.NameAr : line.NameAr,
            Show.Money,
            line => Show.Quantity(line.Quantity),
            words);
        return InvoicePdf.Render(model);
    }
}
