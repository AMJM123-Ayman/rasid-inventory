# 0008. QuestPDF with Noto Naskh Arabic for invoice PDFs

Date: 2026-12-16
Status: Accepted

## Context
Issued invoices are printed as PDF in the company's language. Arabic needs real shaping (joined letters), right-to-left layout, and digits and Latin codes (SKUs, invoice numbers) that keep their own order. The app runs in a Linux container with no system fonts.

## Decision
- QuestPDF 2026.9.2 under its Community licence (terms read on 2026-12-16: free for individuals and for businesses under USD 1M annual gross revenue, and for open-source projects; no attribution required).
- Noto Naskh Arabic (v2.021, Regular and Bold, SIL Open Font License 1.1), embedded in `Rasid.Infrastructure.dll` and registered once at start-up. Its OFL text sits next to the font files in `src/Rasid.Infrastructure/Fonts`.
- `UseSystemFonts = false` and `ThrowOnMissingTextGlyphs = true`, so a missing glyph fails a test instead of printing empty boxes, and the output does not depend on the machine.

A throwaway test rendered an A4 invoice with a right-to-left page, an Arabic title, a five-column table and Latin codes, with system fonts off. Checked by eye: letters joined, words and columns run right to left, `SKU-001`, `INV-2026-0001` and amounts keep their left-to-right order, brackets mirror correctly.

## Alternatives considered
- iText or Aspose: commercial licences for closed use.
- HTML to PDF through a headless browser: a browser in the container image for one feature.
- PdfSharp/MigraDoc: no complex-script shaping for Arabic without extra work.

## Consequences
- A sentence that mixes Arabic with codes and numbers follows the Unicode bidi rules, which can reorder the parts. The invoice keeps codes, quantities and money in their own table cells or spans instead of building one mixed string.
- Some QuestPDF names changed in 2026.9 (`RegisterFontFromStream`, `UseSystemFonts`, `ThrowOnMissingTextGlyphs`; the `Fonts` class is obsolete). Use the new names.
- If the company grows past the licence threshold, the licence must be bought or the library replaced.

## Update 2026-12-17
Building the real invoice showed the spike was wrong about one thing: Noto Naskh Arabic v2.021 has digits and some punctuation but no Latin letters and no `-`, `/`, `#`, `%` or brackets (checked with fontTools on the release files). The spike only passed because its codes fell back to a font I did not notice. Text now uses `FontFamily("Lato", "Noto Naskh Arabic")`: Lato ships inside the QuestPDF package (its licence is in the package's `ExternalDependencyLicenses`), so no extra download, and every glyph Lato lacks comes from Noto. `ThrowOnMissingTextGlyphs` stays on, and the tests print invoices in an Arabic company and an English one with Latin names, phone numbers with `+`, brackets and `/`.
