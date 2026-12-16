# Rasid (رصيد)

Stock and invoicing for small trading companies in Egypt and Saudi Arabia: warehouses, items, stock movements and VAT invoices, in Arabic and English. Several companies share one installation, and each one only ever sees its own data.

Built with .NET 11, ASP.NET Core, EF Core and SQL Server.

**Status:** work in progress. The foundation and the API below are built and tested. The screens, items, stock ledger and invoices are next (see [Planned](#planned)).

## Who it is for

- **Owner**: sets up the company, warehouses and users, sees everything.
- **Storekeeper**: receives and moves stock.
- **Accountant**: issues invoices and reads reports.

## Built so far

- Sign up creates a company and its owner in one step. Egypt starts with EGP and 14% VAT, Saudi Arabia with SAR and 15%.
- Sign in returns a JWT. Five wrong passwords lock the account for 15 minutes, and sign-in endpoints are rate limited.
- The owner invites users by role. An invitation link works once and for 7 days; only its SHA-256 hash is stored.
- Warehouses: list (paged), view, add, edit. Codes are unique per company. An edit must send the version it read, so two people editing at once cannot silently overwrite each other (the second gets 409).
- Errors come back as ProblemDetails, and every response carries an `X-Correlation-Id`.

## The interesting parts

**One database, many companies.** Every company-owned table has a `TenantId`. The company comes only from the signed-in user's token, never from the request. EF Core query filters add it to every query, and fail closed: with no company, a query returns nothing. A save interceptor refuses to write a row into another company or move a row between companies. Another company's record answers 404, the same as one that does not exist. The isolation tests were checked by breaking the filter on purpose and watching them fail.

**Permissions in one table.** Roles map to permissions in a single place (`RolePermissions`). Endpoints ask for a permission, not a role, and everything requires sign-in unless marked otherwise.

**Decisions written down.** The reasons behind the main choices, including how stock will never go below zero under concurrent sales and how invoice numbers stay gapless, are in [`docs/decisions`](docs/decisions). The table diagram is in [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md).

## API

| Method | Path | Who |
|---|---|---|
| POST | `/api/v1/auth/signup` | anyone |
| POST | `/api/v1/auth/token` | anyone |
| GET | `/api/v1/auth/me` | signed in |
| GET | `/api/v1/warehouses?page=1&pageSize=20` | signed in |
| GET | `/api/v1/warehouses/{id}` | signed in |
| POST | `/api/v1/warehouses` | owner |
| PUT | `/api/v1/warehouses/{id}` | owner |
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

Last run on 2026-12-16: 61 tests, 61 passed (13 unit, 48 integration). They cover company isolation on reads and writes, sign up, sign in, lockout, tampered tokens, rate limits, permissions per role, warehouse paging, duplicates and stale edits, and invitations (expiry, reuse, wrong role).

Checked by hand: the Docker build, `/health`, sign-up with an Arabic company name, and an Arabic warehouse name round trip.

Not tested yet: the app behind a real reverse proxy, and performance under load.

## Known limitations

- API only for now; no screens yet.
- Role changes reach a user at their next token, up to 60 minutes later.
- Rate limits count by client IP. Behind a proxy this needs forwarded headers, which will be set up with the hosting.
- No HTTPS redirect inside the app; TLS is expected to end at the host's proxy.

## Planned

- Arabic and English screens (right to left for Arabic).
- Items and units, stock in, out and transfers through an append-only ledger.
- Sales invoices with VAT and gapless numbers, printed as Arabic PDF (QuestPDF, already tried in a spike: [decision 0008](docs/decisions/0008-pdf-library.md)).
- Dashboard and low-stock alerts, then a live demo.
