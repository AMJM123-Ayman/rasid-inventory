using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using Rasid.Application.Common;
using Rasid.Application.Invoices;
using Rasid.Application.Security;
using Rasid.Domain.Invoices;
using Rasid.Infrastructure.Invoices;
using Rasid.Infrastructure.Pdf;
using Rasid.Web.Infrastructure;

namespace Rasid.Web.Screens;

[Route("{culture:culture}/invoices")]
[RequirePermission(Permission.ManageInvoices)]
public sealed class InvoiceScreensController(InvoiceService invoices, InvoicePosting posting, IStringLocalizer<SharedResource> text) : ScreenController
{
    private const int SpareLines = 3;

    [HttpGet("")]
    public async Task<IActionResult> Index(InvoiceStatus? status, string? q, int page = 1, CancellationToken ct = default)
    {
        ViewData["Status"] = status;
        ViewData["Search"] = q;
        return View(await invoices.ListAsync(status, q, new PageRequest(page), ct));
    }

    [HttpGet("new")]
    public async Task<IActionResult> Create(CancellationToken ct)
    {
        var form = new InvoiceForm { Lines = [.. Enumerable.Range(0, SpareLines).Select(_ => new InvoiceLineForm())] };
        var lists = await invoices.PickListsAsync(ct);
        // One warehouse is the common case for a small shop: pick it instead of making the user do it.
        if (lists.Warehouses.Count == 1)
        {
            form.WarehouseId = lists.Warehouses[0].Id;
        }

        return EditorView(form, lists);
    }

    [HttpPost("new")]
    public Task<IActionResult> Create(InvoiceForm form, string? act, CancellationToken ct) => SaveAsync(null, form, act, ct);

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Show(Guid id, CancellationToken ct) =>
        await invoices.GetAsync(id, ct) is { } invoice ? View(invoice) : NotFound();

    /// <summary>Printed in the company's language, whatever language the screen is in, since it goes to the customer.</summary>
    [HttpGet("{id:guid}/pdf")]
    public async Task<IActionResult> Pdf(Guid id, CancellationToken ct)
    {
        var invoice = await invoices.GetAsync(id, ct);
        if (invoice is null || invoice.Number is null)
        {
            return NotFound();
        }

        var company = await invoices.CompanyAsync(ct);
        var bytes = InvoicePdfs.Render(invoice, company, text);
        return File(bytes, "application/pdf", $"{invoice.Number}.pdf");
    }

    [HttpGet("{id:guid}/edit")]
    public async Task<IActionResult> Edit(Guid id, CancellationToken ct)
    {
        var invoice = await invoices.GetAsync(id, ct);
        if (invoice is null)
        {
            return NotFound();
        }

        if (invoice.Status != InvoiceStatus.Draft)
        {
            return LocalRedirect($"/{Culture}/invoices/{id}");
        }

        var form = new InvoiceForm
        {
            CustomerId = invoice.CustomerId,
            WarehouseId = invoice.WarehouseId,
            Version = invoice.Version,
            Lines = [.. invoice.Lines.Select(l => new InvoiceLineForm { ItemId = l.ItemId, Quantity = l.Quantity, UnitPrice = l.UnitPrice }), new InvoiceLineForm()],
        };
        ViewData["InvoiceId"] = id;
        return EditorView(form, await invoices.PickListsAsync(ct));
    }

    [HttpPost("{id:guid}/edit")]
    public Task<IActionResult> Edit(Guid id, InvoiceForm form, string? act, CancellationToken ct) => SaveAsync(id, form, act, ct);

    [HttpPost("{id:guid}/delete")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        switch (await invoices.DeleteAsync(id, ct))
        {
            case DraftResult.Deleted:
                TempData["Notice"] = text["DraftDeleted"].Value;
                return LocalRedirect($"/{Culture}/invoices");
            case DraftResult.NotFound:
                return NotFound();
            default:
                TempData["Problem"] = text["InvoiceChanged"].Value;
                return LocalRedirect($"/{Culture}/invoices/{id}");
        }
    }

    [HttpPost("{id:guid}/issue")]
    public async Task<IActionResult> Issue(Guid id, string? version, CancellationToken ct)
    {
        var result = await posting.IssueAsync(id, RowVersion.TryParse(version, out var v) ? v : null, ct);
        if (result is PostResult.NotFound)
        {
            return NotFound();
        }

        if (result is PostResult.Done)
        {
            TempData["Notice"] = text["InvoiceIssued"].Value;
        }
        else
        {
            TempData["Problem"] = Problem(result);
        }

        return LocalRedirect($"/{Culture}/invoices/{id}");
    }

    [HttpPost("{id:guid}/cancel")]
    public async Task<IActionResult> Cancel(Guid id, CancelInvoiceForm form, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            var invoice = await invoices.GetAsync(id, ct);
            if (invoice is null)
            {
                return NotFound();
            }

            ViewData["CancelForm"] = form;
            return View("Show", invoice);
        }

        var result = await posting.CancelAsync(id, form.Reason, RowVersion.TryParse(form.Version, out var v) ? v : null, ct);
        if (result is PostResult.NotFound)
        {
            return NotFound();
        }

        if (result is PostResult.Done)
        {
            TempData["Notice"] = text["InvoiceCancelled"].Value;
        }
        else
        {
            TempData["Problem"] = Problem(result);
        }

        return LocalRedirect($"/{Culture}/invoices/{id}");
    }

    private async Task<IActionResult> SaveAsync(Guid? id, InvoiceForm form, string? act, CancellationToken ct)
    {
        var lists = await invoices.PickListsAsync(ct);
        ViewData["InvoiceId"] = id;
        FillPrices(form, lists);

        // "Add line" and "remove line" only change the page; nothing is saved and nothing is checked yet.
        if (act == "add" || (act?.StartsWith("remove-", StringComparison.Ordinal) ?? false))
        {
            if (act == "add" && form.Lines.Count < Invoice.MaxLines)
            {
                form.Lines.Add(new InvoiceLineForm());
            }
            else if (int.TryParse(act["remove-".Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var index) && index < form.Lines.Count)
            {
                form.Lines.RemoveAt(index);
            }

            ModelState.Clear();
            return EditorView(form, lists);
        }

        var used = form.UsedLines().ToList();
        foreach (var (line, index) in used)
        {
            if (line.ItemId is null)
            {
                ModelState.AddModelError($"Lines[{index}].ItemId", text["Required", text["Item"]]);
            }

            if (line.Quantity is null)
            {
                ModelState.AddModelError($"Lines[{index}].Quantity", text["Required", text["Quantity"]]);
            }
        }

        if (used.Count == 0)
        {
            ModelState.AddModelError("", text["InvoiceNeedsLine"]);
        }
        else if (used.Count > Invoice.MaxLines)
        {
            ModelState.AddModelError("", text["TooManyLines", Invoice.MaxLines]);
        }

        if (!ModelState.IsValid)
        {
            return EditorView(form, lists);
        }

        var input = new DraftInput(
            form.CustomerId,
            form.WarehouseId!.Value,
            [.. used.Select(x => new InvoiceLineInput(x.Line.ItemId!.Value, x.Line.Quantity!.Value, x.Line.UnitPrice!.Value))]);

        DraftResult result;
        if (id is { } existing)
        {
            if (!RowVersion.TryParse(form.Version, out var version))
            {
                return BadRequest();
            }

            result = await invoices.UpdateAsync(existing, input, version, ct);
        }
        else
        {
            result = await invoices.CreateAsync(input, ct);
        }

        switch (result)
        {
            case DraftResult.Saved saved:
                TempData["Notice"] = text["DraftSaved"].Value;
                return LocalRedirect($"/{Culture}/invoices/{saved.Invoice.Id}");
            case DraftResult.Invalid invalid:
                var key = invalid.LineNo is { } lineNo ? $"Lines[{used[lineNo - 1].Index}].ItemId" : invalid.Field;
                ModelState.AddModelError(key, text["NotUsable"]);
                return EditorView(form, lists);
            case DraftResult.Stale:
                ModelState.AddModelError("", text["InvoiceChanged"]);
                return EditorView(form, lists);
            case DraftResult.NotDraft:
                return LocalRedirect($"/{Culture}/invoices/{id}");
            default:
                return NotFound();
        }
    }

    /// <summary>A line with an item but no price takes the item's price, like a shop's price list.</summary>
    private void FillPrices(InvoiceForm form, InvoicePickLists lists)
    {
        for (var i = 0; i < form.Lines.Count; i++)
        {
            var line = form.Lines[i];
            if (line.ItemId is { } itemId && line.UnitPrice is null && lists.Items.FirstOrDefault(x => x.Id == itemId) is { } item)
            {
                line.UnitPrice = item.SalePrice;
                // The posted empty value would otherwise be shown again instead of the price.
                ModelState.Remove($"Lines[{i}].UnitPrice");
            }
        }
    }

    private ViewResult EditorView(InvoiceForm form, InvoicePickLists lists)
    {
        ViewData["Lists"] = lists;
        return View("Edit", form);
    }

    private string Problem(PostResult result) => result switch
    {
        PostResult.Shortage s => text["LineShort", s.LineNo, Screens.Show.Quantity(s.Available)].Value,
        PostResult.Empty => text["InvoiceNeedsLine"].Value,
        PostResult.InactiveWarehouse => text["WarehouseInactive"].Value,
        PostResult.WrongStatus => text["InvoiceNotInThatState"].Value,
        _ => text["InvoiceChanged"].Value,
    };
}
