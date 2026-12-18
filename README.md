# Rasid (رصيد)

Stock and invoicing for small trading companies in Egypt and Saudi Arabia: warehouses, items, stock movements and VAT invoices, in Arabic and English. Several companies share one installation, and each one only ever sees its own data.

Built with .NET 11, ASP.NET Core, EF Core and SQL Server.

**Status:** work in progress. The foundation, items, warehouses, the stock ledger, customers, VAT invoices, the dashboard, live low-stock alerts, the audit log, users, company settings and the demo mode are built and tested, as an API and as screens in Arabic and English. The demo is online (see [Live demo](#live-demo)).

![Dashboard in English](docs/screenshots/en-dashboard.png)

| | |
|---|---|
| ![An issued invoice](docs/screenshots/en-invoice.png) | ![Stock on hand](docs/screenshots/en-stock.png) |
| ![The same dashboard in Arabic](docs/screenshots/ar-dashboard.png) | ![Audit log](docs/screenshots/en-audit.png) |

![Dashboard, invoices and stock on a phone](docs/screenshots/en-phone.png)

The printed invoice is in the company's language, right to left for Arabic: [invoice-pdf.png](docs/screenshots/invoice-pdf.png). More screens, in both languages, are in [docs/screenshots](docs/screenshots). They were taken from the live demo on 18 December 2026.

## Live demo

Link: https://rasid-inventory.runasp.net

The sign-in page has a "Try Rasid without signing up" button. It signs you in as the owner of a sample company with two weeks of made-up data: ten car parts, two warehouses, receipts and a transfer, about twenty invoices (one cancelled, one still a draft), a stock count and one item under its minimum. Every visitor shares that company, and it is wiped and filled again on the first click of each new day. A ribbon on every page says it is sample data. Inviting users and changing the company settings are turned off there: an invitation would create a real account with someone's email, and a renamed company would greet every later visitor.

The demo runs on a free shared .NET host (MonsterASP.NET) with its free SQL Server database. The host may put the site to sleep when nobody is using it, so the first visit after a quiet spell takes a while. How it is set up: [docs/DEPLOY.md](docs/DEPLOY.md) and [decision 0010](docs/decisions/0010-demo-on-shared-hosting.md).

## Who it is for

- **Owner**: sets up the company, warehouses and users, sees everything.
- **Storekeeper**: receives and moves stock.
- **Accountant**: issues invoices and reads reports.

## Built so far

- Sign up creates a company and its owner in one step. Egypt starts with EGP and 14% VAT, Saudi Arabia with SAR and 15%.
- Sign in returns a JWT. Five wrong passwords lock the account for 15 minutes, and sign-in endpoints are rate limited.
- The owner invites users by role. An invitation link works once and for 7 days; only its SHA-256 hash is stored.
- Warehouses: list (paged), view, add, edit. Codes are unique per company. An edit must send the version it read, so two people editing at once cannot silently overwrite each other (the second gets 409).
- Items: SKU, Arabic name, optional English name, unit, sale price and a minimum quantity. Search by SKU or either name.
- Stock: receive, issue, transfer between warehouses, and count (the difference is recorded). Every change is a row in a movement ledger that is never edited; the balance table is kept in step inside the same transaction. The stock page shows each item per warehouse with chips for "below minimum" and "out of stock".
- Customers: name, phone and an optional tax number, searchable by name or phone. A sale can also go to "cash customer" with no record.
- Invoices: a draft can be changed or deleted freely. Issuing it takes the stock out, gives it the next number (`INV-2026-0001`, per company, per year in the company's time zone) and locks it. An issued invoice can only be cancelled, with a reason; cancelling puts the stock back and the number stays used. Prices include VAT, and VAT is taken out of each line ([decision 0007](docs/decisions/0007-vat.md)). Issued and cancelled invoices download as an A4 PDF in the company's language, right to left for Arabic.
- Dashboard: today's and this month's sales, invoices issued, the 5 best sellers by quantity, a 14-day sales chart and every balance at or below its minimum with a button to receive more. "Today" starts at midnight in the company's own time zone. The storekeeper sees only the low-stock part (the API returns no sales figures for that role).
- A background job writes one summary row per company per finished day (sales, invoices, low-stock count). It runs every 30 minutes instead of once at midnight, because companies sit in different time zones and a server that was down catches up on its own. Each company is processed inside its own company scope, so the same filters protect it.
- Live low-stock alerts (SignalR): when a sale, issue, transfer or count takes a balance from above its minimum to at or below it, every open page of that company shows a notice with a button to receive more. Each connection joins only its own company's group, taken from the sign-in cookie, never from the browser. It rings once when the line is crossed, not on every sale after that, and it is sent only after the change is saved; if sending fails, the sale still stands.
- Audit log for the owner: who created, changed, issued, cancelled or deleted an item, warehouse, customer or invoice, who invited whom and who joined, with the old and new value of each field. The rows are added inside the same save as the change, so a change and its record commit together or not at all, and a refused save leaves nothing behind. Stock movements are not copied into it, because the movement log already is an insert-only record of who moved what.
- Users (owner only): invite by email with a role and get a one-time link to send (no email sending in v1; only the link's hash is stored, so it is shown once), see pending invitations and revoke them, change a member between storekeeper and accountant, or remove them. The accept page asks the invited person for a password and signs them in.
- A changed role or a removed member counts on the very next request: the screens' cookie is checked against the membership on every request and reissued when the role or company details changed, and an API token whose membership changed is refused. It costs one primary-key read per request.
- Company settings (owner only): name, VAT rate and language. Country, currency and time zone are fixed at sign-up, because issued invoices, invoice years and daily summaries were worked out with them. A new VAT rate applies to invoices issued from then on.
- Errors come back as ProblemDetails, and every response carries an `X-Correlation-Id`.
- Screens in Arabic (right to left) and English: sign up, sign in, the stock overview (value, status chart, what needs reordering, latest movements, then every balance), movements, the four movement forms, items, warehouses, customers and invoices (list with status filter, a draft form that works without JavaScript, the invoice page with issue, cancel and PDF). The language is in the address (`/ar/...`, `/en/...`) and the switch keeps you on the same page. Layout and colours follow [`docs/DESIGN.md`](docs/DESIGN.md); the same pages work on a phone, where the stock list turns into cards. Number boxes accept Arabic digits (١٢٫٥) as well as 12.5.

## How it fits together

```mermaid
flowchart TB
    browser["Browser<br/>Arabic and English"]
    client["API client"]

    web["<b>Rasid.Web</b><br/>screens: cookie<br/>API /api/v1: JWT<br/>SignalR: stock alerts"]
    app["<b>Rasid.Application</b><br/>use cases<br/>permission checks"]
    domain["<b>Rasid.Domain</b><br/>stock never below zero<br/>invoice states<br/>VAT per line"]
    infra["<b>Rasid.Infrastructure</b><br/>EF Core company filter<br/>save guard on writes<br/>Identity, PDF<br/>daily summary job"]
    db[("SQL Server")]

    browser --> web
    client --> web
    web --> app
    app --> domain
    app --> infra
    infra --> db
```

Both front doors call the same use cases, so the permission checks and the company filter are the same for the screens and the API. `Rasid.Domain` has no framework packages, and the use cases reach the database only through interfaces (`IRasidDb`, `ICurrentTenant`) that `Rasid.Infrastructure` fills in. More detail and the table diagram are in [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md).

## The interesting parts

**One database, many companies.** Every company-owned table has a `TenantId`. The company comes only from the signed-in user's token, never from the request. EF Core query filters add it to every query, and fail closed: with no company, a query returns nothing. A save interceptor refuses to write a row into another company or move a row between companies. Another company's record answers 404, the same as one that does not exist. The isolation tests were checked by breaking the filter on purpose and watching them fail.

**Permissions in one table.** Roles map to permissions in a single place (`RolePermissions`). Endpoints ask for a permission, not a role, and everything requires sign-in unless marked otherwise.

**Two front doors, one set of rules.** The API uses a JWT; the screens use an HttpOnly cookie with antiforgery tokens on every form. The cookie is never accepted under `/api`, so another site cannot make a signed-in browser call the API. Both doors go through the same services, permission checks and company filters.

**Stock that cannot go below zero, even at the same second.** Taking stock is one SQL statement: `UPDATE ... SET Quantity = Quantity - @q WHERE Quantity >= @q`. If two people take the last 3 of 5 at once, the database lets one through and the other gets 0 rows and a 409 with what is left. A CHECK constraint backs this up. A count sends the balance it saw, so a sale made while someone was counting is not wiped out. Tests fire these requests in parallel, including a burst of 60 mixed operations, then check that every balance equals the sum of its movements.

**Invoice numbers with no gaps.** A tax office expects 0001, 0002, 0003 with nothing missing. The next number comes from a counter row per company and year, locked inside the same transaction that takes the stock, and taken last, after every line has passed. If any line is short, the whole issue rolls back and the number is never used. A test issues 20 invoices at the same moment and checks it gets exactly 1 to 20 ([decision 0006](docs/decisions/0006-invoice-numbering.md)).

**Decisions written down.** The reasons behind the main choices, including how stock will never go below zero under concurrent sales and how invoice numbers stay gapless, are in [`docs/decisions`](docs/decisions). The table diagram is in [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md).

## API

The full description is generated from the code as OpenAPI at `/openapi/v1.json`, with a page to read and try it at `/api-docs` (on in Development, and on the live demo). Get a token from `/api/v1/auth/token` and paste it as the Bearer token there.

| Method | Path | Who |
|---|---|---|
| POST | `/api/v1/auth/signup` | anyone |
| POST | `/api/v1/auth/token` | anyone |
| GET | `/api/v1/auth/me` | signed in |
| GET | `/api/v1/warehouses?page=1&pageSize=20` | signed in |
| GET | `/api/v1/warehouses/{id}` | signed in |
| POST | `/api/v1/warehouses` | owner, storekeeper |
| PUT | `/api/v1/warehouses/{id}` | owner, storekeeper |
| GET | `/api/v1/items?q=&page=1` | signed in |
| GET | `/api/v1/items/{id}` | signed in |
| POST | `/api/v1/items` | owner, storekeeper |
| PUT | `/api/v1/items/{id}` | owner, storekeeper |
| GET | `/api/v1/stock?warehouseId=&q=&status=Low` | signed in |
| GET | `/api/v1/stock/movements` | signed in |
| POST | `/api/v1/stock/receipts` | owner, storekeeper |
| POST | `/api/v1/stock/issues` | owner, storekeeper |
| POST | `/api/v1/stock/transfers` | owner, storekeeper |
| POST | `/api/v1/stock/adjustments` | owner, storekeeper |
| GET | `/api/v1/customers?q=&page=1` | owner, accountant |
| GET | `/api/v1/customers/{id}` | owner, accountant |
| POST | `/api/v1/customers` | owner, accountant |
| PUT | `/api/v1/customers/{id}` | owner, accountant |
| GET | `/api/v1/invoices?status=Issued&q=&page=1` | owner, accountant |
| GET | `/api/v1/invoices/{id}` | owner, accountant |
| POST | `/api/v1/invoices` | owner, accountant |
| PUT | `/api/v1/invoices/{id}` (drafts only) | owner, accountant |
| DELETE | `/api/v1/invoices/{id}` (drafts only) | owner, accountant |
| POST | `/api/v1/invoices/{id}/issue` | owner, accountant |
| POST | `/api/v1/invoices/{id}/cancel` | owner, accountant |
| GET | `/api/v1/invoices/{id}/pdf` | owner, accountant |
| GET | `/api/v1/dashboard` | signed in (sales part: owner, accountant) |
| GET | `/api/v1/audit` | owner |
| GET, PUT | `/api/v1/company` | owner |
| GET | `/api/v1/users` | owner |
| PUT | `/api/v1/users/{id}/role` | owner |
| DELETE | `/api/v1/users/{id}` | owner |
| DELETE | `/api/v1/invitations/{id}` | owner |
| POST | `/api/v1/invitations` | owner |
| POST | `/api/v1/invitations/accept` | anyone with the link |
| GET | `/health` | anyone |

## Run it

With Docker:

```bash
cp .env.example .env    # then set both values; the signing key needs 32+ characters
docker compose up --build
```

The API listens on http://localhost:8080 and applies the database migrations on start.

Without Docker you need the [.NET 11 SDK](https://dotnet.microsoft.com/download) and a SQL Server. Set the connection string and a signing key, then run:

```bash
dotnet user-secrets set "ConnectionStrings:Default" "Server=localhost,1433;Database=Rasid;User Id=sa;Password=<yours>;TrustServerCertificate=True" --project src/Rasid.Web
dotnet user-secrets set "Jwt:SigningKey" "<at least 32 random characters>" --project src/Rasid.Web
dotnet run --project src/Rasid.Web
```

## Settings

| Setting | Example | Notes |
|---|---|---|
| `ConnectionStrings:Default` | see above | SQL Server |
| `Jwt:SigningKey` | `<32+ characters>` | The app will not start with a shorter one |
| `Jwt:Issuer`, `Jwt:Audience` | `rasid` | Defaults are fine for local use |
| `Database:MigrateOnStartup` | `true` | Always on in Development |
| `RateLimits:AuthPermitLimit` | `10` | Sign-in attempts per minute per IP |
| `Demo:Enabled` | `true` | Shows the demo button; off unless set |
| `DataProtection:KeysPath` | `/keys` | Where cookie keys live; Docker uses a volume |
| `DataProtection:InDatabase` | `true` | Keeps cookie keys in the database instead, for hosts without a lasting disk |
| `ApiDocs:Enabled` | `true` | Serves `/openapi/v1.json` and `/api-docs`; on by default in Development only |
| `ForwardedHeaders:Enabled` | `true` | Trust X-Forwarded-Proto/For from the proxy in front. Only when nothing can reach the app around it |

## Tests

```bash
dotnet test
```

Integration tests start a real SQL Server in Docker (Testcontainers), so Docker must be running.

Last run on 2026-12-18: 190 tests, 190 passed (39 unit, 151 integration). They cover company isolation on reads and writes, sign up, sign in, lockout, tampered tokens, rate limits, permissions per role, warehouse paging, duplicates and stale edits, invitations (expiry, reuse, wrong role), and the screens: cookie flags, antiforgery, redirects that stay on the site, the cookie being refused by the API, right-to-left Arabic pages, and that every screen text exists in both languages. For stock: parallel takes of the last units, a transfer that is short on one side changing neither, stale counts, another company's items, and the database refusing a negative balance written by hand. For invoices: VAT and rounding per line, 20 parallel issues getting 1 to 20, the same draft issued twice at once going through once, a short line naming itself and changing nothing, cancel returning stock and keeping the number, each company counting from 0001, the year following the company's time zone, editing an issued invoice refused, other companies' invoices, customers and items unreachable, the storekeeper kept out, and PDFs for issued and cancelled invoices but not drafts. For the dashboard: an invoice at 23:30 Cairo time counted on its own day even though UTC puts it with the next one, Egypt's skipped midnight in April, cancelled invoices left out of sales, the storekeeper getting no sales figures, and the summary job writing each day once and never rewriting it. For live alerts: a real SignalR client hears the alert once when the minimum is crossed and not on the next sale, another company's page hears nothing, and a visitor who is not signed in cannot connect. For the audit log: a price change keeping both prices, an invoice's created, issued and cancelled steps in order with the reason, a user who joins by invitation recorded as themself, the storekeeper and accountant refused, another company seeing nothing, and a duplicate SKU leaving no entry. For users and settings: a role change ending the old token and showing on the member's next page, a removed member locked out of the screens, the API and sign-in, the owner unable to remove or demote themself, nobody made owner, another company's member not found, a revoked link refused, an email with an account refused at invite time, the accept page with a bad link, and a new VAT rate applying to the next invoice only. For the demo: the button landing on the dashboard with the sample ribbon, no button and a 404 when the setting is off, four clicks at the same moment filling one company, yesterday's company replaced and its visitor signed out, the sample data adding up (balances equal their movements, invoice numbers without gaps in issue order, one cancelled, one draft, daily summaries with sales), no password or token for the demo owner, its email domain refused at sign-up, team and settings changes refused only in the sample company, cookie keys stored in the database read by a second app instance, and a Secure cookie for a request forwarded as https. For the API description and browser protections: only `/api/v1` routes in the document with the Bearer scheme, no docs unless turned on, the CSP, nosniff and frame headers on pages, no address of another site in the page, the font served from the app, and the invitation page keeping its no-referrer rule.

Checked by hand in Chrome: the Docker build, sign-up, warehouses, items, stock on hand, movements and the movement forms (including a short issue typed in Arabic digits), and the invoice list, draft form, invoice page, customer pages and the dashboard, in both languages, at desktop width and at 390 px. The Arabic invoice PDF was opened and read by eye: joined letters, right-to-left columns, and the date and tax number in the right order.

Not tested yet: performance under load.

## Security

Threats, entry points and the control for each are in [docs/SECURITY.md](docs/SECURITY.md).

## Known limitations

- A removed member's account stays (movements and invoices point at who made them) and a user belongs to one company, so the same email cannot be invited again.
- Ownership cannot be handed to another user yet.
- Rate limits count by client IP, which behind a proxy needs `ForwardedHeaders:Enabled`.
- The demo company is shared: one visitor's invoices and edits are seen by the others until the next day's reset.
- No HTTPS redirect inside the app; the host redirects http to https. Cookies are marked Secure on https requests only, so local Docker over plain http still works.
- The app never edits or deletes audit rows, but the database does not stop someone with direct SQL access from doing so. Line edits on a draft invoice show as changes to its totals, not line by line; once issued, an invoice cannot change.
- The item picker on the movement and invoice forms lists every active item. Fine for a few hundred items; a search box will replace it for larger catalogues.

## Planned

- The company's own tax number and address on the printed invoice (not stored yet), and a QR code for Saudi e-invoicing.
