using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using Rasid.Application.Common;
using Rasid.Application.Invoices;
using Rasid.Application.Security;
using Rasid.Domain.Invoices;
using Rasid.Infrastructure.Invoices;
using Rasid.Web.Infrastructure;
using Rasid.Web.Screens;

namespace Rasid.Web.Api.Invoices;

public sealed record InvoiceLineRequest(
    [Required] Guid? ItemId,
    [Range(typeof(decimal), "0.001", "1000000000"), MaxDecimals(3)] decimal Quantity,
    [Range(typeof(decimal), "0", "100000000"), MaxDecimals(2)] decimal UnitPrice);

public sealed record SaveInvoiceRequest(
    Guid? CustomerId,
    [Required] Guid? WarehouseId,
    [Required, MaxLength(Invoice.MaxLines)] IReadOnlyList<InvoiceLineRequest> Lines,
    string? Version = null);

public sealed record VersionRequest(string? Version);

public sealed record CancelInvoiceRequest([Required, StringLength(Invoice.CancelReasonMaxLength)] string Reason, string? Version);

[ApiController]
[Route("api/v1/invoices")]
[RequirePermission(Permission.ManageInvoices)]
public sealed class InvoicesController(InvoiceService invoices, InvoicePosting posting, IStringLocalizer<SharedResource> text) : ControllerBase
{
    [HttpGet]
    public Task<InvoicePage> List(InvoiceStatus? status, string? q, int page = 1, int pageSize = PageRequest.DefaultSize, CancellationToken ct = default) =>
        invoices.ListAsync(status, q, new PageRequest(page, pageSize), ct);

    [HttpGet("{id:guid}", Name = nameof(GetInvoice))]
    public async Task<ActionResult<InvoiceDto>> GetInvoice(Guid id, CancellationToken ct) =>
        await invoices.GetAsync(id, ct) is { } invoice ? invoice : NotFound();

    [HttpPost]
    public async Task<IActionResult> Create(SaveInvoiceRequest request, CancellationToken ct) =>
        ToResponse(await invoices.CreateAsync(ToInput(request), ct), created: true);

    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Update(Guid id, SaveInvoiceRequest request, CancellationToken ct)
    {
        if (!RowVersion.TryParse(request.Version, out var version))
        {
            return MissingVersion();
        }

        return ToResponse(await invoices.UpdateAsync(id, ToInput(request), version, ct), created: false);
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct) =>
        await invoices.DeleteAsync(id, ct) switch
        {
            DraftResult.Deleted => NoContent(),
            var other => ToResponse(other, created: false),
        };

    /// <summary>The printed invoice, in the company's language. Drafts have no number yet, so they are 404.</summary>
    [HttpGet("{id:guid}/pdf")]
    [Produces("application/pdf")]
    public async Task<IActionResult> Pdf(Guid id, CancellationToken ct)
    {
        var invoice = await invoices.GetAsync(id, ct);
        if (invoice?.Number is null)
        {
            return NotFound();
        }

        return File(InvoicePdfs.Render(invoice, await invoices.CompanyAsync(ct), text), "application/pdf", $"{invoice.Number}.pdf");
    }

    [HttpPost("{id:guid}/issue")]
    public async Task<IActionResult> Issue(Guid id, VersionRequest request, CancellationToken ct) =>
        await PostedAsync(id, await posting.IssueAsync(id, Version(request.Version), ct), ct);

    [HttpPost("{id:guid}/cancel")]
    public async Task<IActionResult> Cancel(Guid id, CancelInvoiceRequest request, CancellationToken ct) =>
        await PostedAsync(id, await posting.CancelAsync(id, request.Reason, Version(request.Version), ct), ct);

    private static DraftInput ToInput(SaveInvoiceRequest r) =>
        new(r.CustomerId, r.WarehouseId!.Value, [.. r.Lines.Select(l => new InvoiceLineInput(l.ItemId!.Value, l.Quantity, l.UnitPrice))]);

    // The version is optional on issue and cancel: the status check already stops a second issue.
    private static byte[]? Version(string? value) => RowVersion.TryParse(value, out var version) ? version : null;

    private async Task<IActionResult> PostedAsync(Guid id, PostResult result, CancellationToken ct) => result switch
    {
        PostResult.Done => Ok(await invoices.GetAsync(id, ct)),
        PostResult.NotFound => NotFound(),
        PostResult.Stale => Changed(),
        PostResult.WrongStatus w => Problem(statusCode: StatusCodes.Status409Conflict, title: "Wrong status",
            detail: $"The invoice is {w.Status}."),
        PostResult.Empty => Problem(statusCode: StatusCodes.Status400BadRequest, title: "No lines",
            detail: "Add at least one line before issuing."),
        PostResult.InactiveWarehouse => Problem(statusCode: StatusCodes.Status400BadRequest, title: "Inactive warehouse",
            detail: "The invoice's warehouse is inactive."),
        PostResult.Shortage s => Problem(statusCode: StatusCodes.Status409Conflict, title: "Not enough stock",
            detail: string.Create(CultureInfo.InvariantCulture, $"Line {s.LineNo}: only {s.Available:0.###} available. Nothing was saved.")),
        _ => throw new InvalidOperationException(result.ToString()),
    };

    private IActionResult ToResponse(DraftResult result, bool created) => result switch
    {
        DraftResult.Saved saved when created => CreatedAtRoute(nameof(GetInvoice), new { id = saved.Invoice.Id }, saved.Invoice),
        DraftResult.Saved saved => Ok(saved.Invoice),
        DraftResult.NotFound => NotFound(),
        DraftResult.Stale => Changed(),
        DraftResult.NotDraft n => NotDraft(n.Status),
        DraftResult.Invalid i => Problem(statusCode: StatusCodes.Status400BadRequest, title: "Not usable",
            detail: i.LineNo is { } line
                ? string.Create(CultureInfo.InvariantCulture, $"Line {line}: the item does not exist or is inactive.")
                : $"{i.Field} does not exist or is inactive."),
        _ => throw new InvalidOperationException(result.ToString()),
    };

    private ObjectResult NotDraft(InvoiceStatus status) => Problem(statusCode: StatusCodes.Status409Conflict, title: "Not a draft",
        detail: $"The invoice is {status}; only drafts can be changed.");

    private ObjectResult Changed() => Problem(statusCode: StatusCodes.Status409Conflict, title: "Invoice changed",
        detail: "Someone changed this invoice after you opened it. Reload and try again.");

    private ActionResult MissingVersion()
    {
        ModelState.AddModelError("Version", "Send the version you read, so a newer edit is not overwritten.");
        return ValidationProblem();
    }
}
