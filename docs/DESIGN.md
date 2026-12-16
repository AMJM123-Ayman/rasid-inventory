# Design

Decided 2026-12-16. The screens look like a back-office tool: a dark sidebar, white working area, one blue accent, dense tables. People use this all day at a desk (owner, accountant), so it favours scanning many rows over big friendly cards. The storekeeper on a phone gets the same colours with larger touch targets and a card list.

Three directions were drawn for the stock screen before choosing: a warm ledger look, this back-office look, and a large-button warehouse-floor look. The phone layout keeps the warehouse-floor idea of cards with a bar showing how far stock is from its minimum.

Starts from `engineering-standards/design/DESIGN_SYSTEM_STARTER.md` and its `tokens.css`. Only the values below differ.

## Colour

Raw values (light theme; dark theme is not planned for the first release):

| Token | Value | Use |
|---|---|---|
| `--navy-9` | `#14202B` | Sidebar, phone header |
| `--navy-8` | `#22324A` | Active item in the sidebar |
| `--navy-text` | `#C9D3DF` | Sidebar links |
| `--navy-muted` | `#8E9BAB` | Sidebar group labels |
| `--blue-6` | `#2453C9` | Accent: primary button, links, active tab |
| `--blue-7` | `#1A3E9A` | Accent hover, text on the subtle accent |
| `--blue-1` | `#E7EDFB` | Selected filter, subtle accent background |
| `--gray-0` | `#FFFFFF` | Surfaces |
| `--gray-1` | `#F6F8FB` | Table header |
| `--gray-2` | `#F1F4F8` | Page background |
| `--gray-3` | `#EBEEF3` | Row lines |
| `--gray-4` | `#DDE2EA` | Card and table borders |
| `--gray-6` | `#7C8592` | Input and secondary button borders |
| `--gray-7` | `#5A6677` | Secondary text |
| `--gray-10` | `#18212D` | Text |
| `--ok` | `#1E8A55` | In stock |
| `--warn` | `#D97706` (dot), `#A04A00` (text) | Below minimum |
| `--danger` | `#B42318` | Out of stock, errors |

Rules:

- Blue is used for the main action, links, the selected filter and the active tab. Nothing decorative is blue.
- Status always has a word next to its colour (dot + "Below minimum"). Colour alone never carries meaning.
- Quantities below minimum are coloured too, so a long list can be scanned by eye.

Contrast, computed 2026-12-16 (WCAG 2.2):

| Pair | Ratio |
|---|---|
| Text on white | 16.23 |
| Secondary text on white / table header / page | 5.83 / 5.48 / 5.29 |
| White on blue button | 6.65 |
| Sidebar links / group labels on navy | 10.91 / 5.84 |
| Below-minimum text / out-of-stock text on white | 6.04 / 6.57 |
| Selected filter text on its background | 8.14 |
| Input border on white / on page | 3.73 / 3.38 |
| "In stock" dot / "below minimum" dot on white | 4.36 / 3.19 |

The lighter `#C8D0DB` first drawn for input borders gave 1.56 and was replaced.

## Type

- IBM Plex Sans Arabic for Arabic, IBM Plex Sans for English. Weights 400, 500 and 600 only.
- Western digits (1 2 3) in both languages, as every Arabic business product measured does (see `engineering-standards/design/DESIGN_REFERENCES.md`).
- `font-variant-numeric: tabular-nums` on tables and totals so digits line up.
- No letter-spacing on Arabic. Arabic body line height 1.7, headings 1.3 to 1.4.

| Use | Size / weight |
|---|---|
| Page title | 24 / 600 (20 on phone) |
| Table text | 14 / 400, item name 600 |
| Secondary line under an item, table headers | 12 / 400 and 12 / 600 |
| Body, form fields | 16 desktop forms, 14 in toolbars and tables |
| Phone quantity | 24 / 600 |

## Shape and size

| | Value |
|---|---|
| Radius | 6 controls, 8 cards and table frame, 999 filters and status dots |
| Control height | 36 toolbar, 40 forms, 32 pagination and filters on desktop, 44 everything on phone |
| Space | 4, 8, 12, 16, 24, 28 (page padding), 40 |
| Sidebar | 210 to 240 px, stacks above content below 768 px |

## Components

- **Sidebar**: product name, then links grouped under small labels (Inventory, Sales, Company). Active link: navy-8 background, white, 600.
- **Top bar** (52 px, white): company and warehouse on one side, language switch and user on the other.
- **Page header**: title, then actions at the opposite end: secondary (outlined) before primary (filled). One primary per page.
- **Filters**: a search field, then pill buttons with counts (`aria-pressed`).
- **Table**: framed in a white box with an 8 px radius, light header row, 1 px row lines, no stripes. The item cell has two lines: name (600) and code plus unit (12, grey). Numbers end-aligned. Pagination under it with "1 to 20 of 248".
- **Phone stock list**: cards with name, code and warehouse, the quantity large at the end, and a thin bar of quantity against minimum. Bottom navigation with four items, 56 px high.

## RTL and mixed text

- `dir="rtl"` on `<html>` for Arabic. Layout uses logical properties only (`padding-inline`, `text-align: start`).
- Latin codes and model numbers inside Arabic text are wrapped in `<bdi dir="ltr">` (`SKU-014`, `5W-30`). Without it, "5W-30 (4 لتر)" showed its bracket in the wrong place.

## Not designed yet

Dashboard, forms (item, movement, invoice), invoice view, empty and error states, dark theme. These follow the rules above and are checked in both languages on phone and desktop as they are built.
