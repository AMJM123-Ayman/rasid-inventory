# Design

Redesigned 2026-12-17. The first look (dark navy sidebar, blue accent, plain tables) read as an old back-office tool, so the screens were redrawn as a modern dashboard: light sidebar, one indigo accent, white cards with large radii, and a stock page that opens with numbers and charts before the table.

The overview was drawn first as a mockup and agreed before any code changed. Behaviour, routes and permissions did not change with the redesign.

## Colour

Light theme only for now.

| Token | Value | Use |
|---|---|---|
| `--ink` | `#101828` | Text, headings |
| `--ink-2` | `#344054` | Labels, sidebar links |
| `--ink-3` | `#475467` | Unselected filters and tabs |
| `--muted` | `#667085` | Secondary text, table headers |
| `--line` / `--line-soft` | `#E6E8EC` / `#EEF0F3` | Card borders / row lines |
| `--field` | `#868F9F` | Input and secondary button borders |
| `--bg` | `#F6F7F9` | Page background |
| `--brand` | `#4F46E5` | Primary button, links, active menu item, value bars |
| `--brand-dark` | `#4338CA` | Hover, text on the soft brand background |
| `--brand-soft` | `#EEF0FF` | Active menu item, icon chips |
| `--ok` / `--ok-text` / `--ok-soft` | `#12B76A` / `#067647` / `#E7F8F0` | In stock |
| `--warn` / `--warn-text` / `--warn-soft` | `#F79009` / `#B54708` / `#FEF4E6` | Below minimum |
| `--danger` / `--danger-text` / `--danger-soft` | `#F04438` / `#B42318` / `#FEECEB` | Out of stock, errors |

Rules:

- The bright status colours (`--ok`, `--warn`, `--danger`) are only for dots, bars and the chart. Text always uses the darker `-text` value.
- Status always has a word next to its colour. Colour alone never carries meaning.
- `#98A2B3` is never used for text that matters (2.6:1 on white).

Contrast, computed 2026-12-17 (WCAG 2.2):

| Pair | Ratio |
|---|---|
| Text on white | 17.75 |
| Labels on white | 10.46 |
| Secondary text on white / on page background | 4.97 / 4.64 |
| White on primary button | 6.29 |
| Active menu text on its background | 6.98 |
| Status text on its pill: in stock / low / out | 5.17 / 4.99 / 5.76 |
| Low / out quantities on white | 5.43 / 6.57 |
| Field border on white | 3.26 |

The first field border, `#D0D5DD`, gave 1.47 and was replaced.

## Type

- Readex Pro for both Arabic and English, weights 300 to 700. One family keeps Arabic and Latin the same height and weight on mixed lines such as "زيت محرك 5W-30".
- Western digits in both languages. `font-variant-numeric: tabular-nums` on tables, totals and the overview numbers.
- No letter-spacing on Arabic. Body line height 1.65 in Arabic, 1.5 in English.

| Use | Size / weight |
|---|---|
| Page title | 30 / 600 (24 on phone) |
| Overview numbers | 30 / 600, the cents and currency 15 / 400 |
| Card titles | 16 / 600 |
| Body and form fields | 15 |
| Tables | 14, item name 500; headers 12 / 500 |

## Shape and size

| | Value |
|---|---|
| Radius | 12 controls, 18 cards, 22 the sign-in card, 999 pills |
| Shadow | `0 1px 2px rgba(16, 24, 40, 0.04)` on cards; the primary button has a soft indigo glow |
| Control height | 44 (36 for small buttons, 40 for filters on desktop) |
| Page padding | 28 / 32 desktop, 20 / 16 phone |
| Sidebar | 264 px, stays in view while the page scrolls |

## Layout and components

- **Sidebar**: logo mark, company card with the user's role, links grouped under "Inventory" and "Sales" (invoices marked "Soon" until they exist), user card at the foot with the sign-out button.
- **Top bar**: item search (goes to the stock page) and the language switch.
- **Stock page** (the overview), top to bottom:
  1. Date and title, with Count and Receive stock buttons.
  2. Four number cards: stock value at sale price with a bar split by warehouse, in stock, below minimum, out of stock. The last two link to the filtered table.
  3. Value by item (top five, bars) beside a ring chart of balance status.
  4. "Needs reordering" (top five, emptiest first) beside the four latest movements.
  5. The full balance table with a segmented status filter, search and warehouse picker. Each quantity has a bar against its minimum.
- **Movements**: one table with an icon per movement type, quantities signed and coloured.
- **Forms**: one white card, at most 640 px wide. Movement forms have a segmented switch above them.
- **Empty states**: an icon chip, a title, one sentence and the main action.

## Phone (below 768 px)

- The sidebar becomes a row of menu links that scrolls sideways; company, user and the "Soon" link are hidden.
- Number cards: stock value full width, the three counts in one row of three.
- The balance table becomes a card list with the quantity large and a bar against the minimum.
- Wide-only table columns (reorder level, status on items, warehouse, reference and time on movements) are hidden.

## RTL and mixed text

- `dir="rtl"` on `<html>` for Arabic. Layout uses logical properties only.
- Latin codes and numbers with decimals inside Arabic text are wrapped in `<bdi dir="ltr">`, so "150,697.75" and "5W-30" read in the right order. The email in the user card is set left to right in CSS.

## Not designed yet

Invoice screens and the invoice PDF, user management, dark theme.
