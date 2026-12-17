# Rasid (رصيد)

Stock and invoicing for small trading companies in Egypt and Saudi Arabia: warehouses, items, stock movements and VAT invoices, in Arabic and English. Several companies share one installation, and each one only ever sees its own data.

Built with .NET 11, ASP.NET Core, EF Core and SQL Server.

**Status:** work in progress. The foundation, items, warehouses and the stock ledger are built and tested, as an API and as screens in Arabic and English. Invoices are next (see [Planned](#planned)).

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
- Errors come back as ProblemDetails, and every response carries an `X-Correlation-Id`.
- Screens in Arabic (right to left) and English: sign up, sign in, the stock overview (value, status chart, what needs reordering, latest movements, then every balance), movements, the four movement forms, items and warehouses. The language is in the address (`/ar/...`, `/en/...`) and the switch keeps you on the same page. Layout and colours follow [`docs/DESIGN.md`](docs/DESIGN.md); the same pages work on a phone, where the stock list turns into cards. Number boxes accept Arabic digits (١٢٫٥) as well as 12.5.

## The interesting parts

**One database, many companies.** Every company-owned table has a `TenantId`. The company comes only from the signed-in user's token, never from the request. EF Core query filters add it to every query, and fail closed: with no company, a query returns nothing. A save interceptor refuses to write a row into another company or move a row between companies. Another company's record answers 404, the same as one that does not exist. The isolation tests were checked by breaking the filter on purpose and watching them fail.

**Permissions in one table.** Roles map to permissions in a single place (`RolePermissions`). Endpoints ask for a permission, not a role, and everything requires sign-in unless marked otherwise.

**Two front doors, one set of rules.** The API uses a JWT; the screens use an HttpOnly cookie with antiforgery tokens on every form. The cookie is never accepted under `/api`, so another site cannot make a signed-in browser call the API. Both doors go through the same services, permission checks and company filters.

**Stock that cannot go below zero, even at the same second.** Taking stock is one SQL statement: `UPDATE ... SET Quantity = Quantity - @q WHERE Quantity >= @q`. If two people take the last 3 of 5 at once, the database lets one through and the other gets 0 rows and a 409 with what is left. A CHECK constraint backs this up. A count sends the balance it saw, so a sale made while someone was counting is not wiped out. Tests fire these requests in parallel, including a burst of 60 mixed operations, then check that every balance equals the sum of its movements.

**Decisions written down.** The reasons behind the main choices, including how stock will never go below zero under concurrent sales and how invoice numbers stay gapless, are in [`docs/decisions`](docs/decisions). The table diagram is in [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md).

## API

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

## Tests

```bash
dotnet test
```

Integration tests start a real SQL Server in Docker (Testcontainers), so Docker must be running.

Last run on 2026-12-17: 106 tests, 106 passed (13 unit, 93 integration). They cover company isolation on reads and writes, sign up, sign in, lockout, tampered tokens, rate limits, permissions per role, warehouse paging, duplicates and stale edits, invitations (expiry, reuse, wrong role), and the screens: cookie flags, antiforgery, redirects that stay on the site, the cookie being refused by the API, right-to-left Arabic pages, and that every screen text exists in both languages. For stock: parallel takes of the last units, a transfer that is short on one side changing neither, stale counts, another company's items, and the database refusing a negative balance written by hand.

Checked by hand in Chrome: the Docker build, sign-up, warehouses, items, stock on hand, movements and the movement forms (including a short issue typed in Arabic digits) in both languages, at desktop width and at 390 px.

Not tested yet: the app behind a real reverse proxy, and performance under load.

## Known limitations

- Role changes reach a user at their next token, up to 60 minutes later.
- Rate limits count by client IP. Behind a proxy this needs forwarded headers, which will be set up with the hosting.
- No HTTPS redirect inside the app; TLS is expected to end at the host's proxy. Cookies are marked Secure on https requests only, so local Docker over plain http still works.
- Fonts load from Google Fonts for now.
- The item picker on the movement forms lists every active item. Fine for a few hundred items; a search box will replace it for larger catalogues.

## Planned

- Screens for users and invoices on top of the same layout.
- Sales invoices with VAT and gapless numbers, printed as Arabic PDF (QuestPDF, already tried in a spike: [decision 0008](docs/decisions/0008-pdf-library.md)).
- Dashboard and low-stock alerts, then a live demo.
