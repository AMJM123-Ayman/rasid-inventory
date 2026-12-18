# Security

What Rasid protects, from whom, and how. Written for this project's size: a multi-company web app with a public demo. It is a review aid, not a certificate. To report a problem, open an issue on GitHub without the details and ask for a contact.

## What is worth protecting

| Asset | Why it matters |
|---|---|
| Each company's data (items, stock, customers, invoices, audit log) | One company must never see or change another's. This is the main promise of the app. |
| Accounts and sessions | Passwords (hashed by ASP.NET Core Identity), the sign-in cookie, API tokens. |
| Invoice numbers and stock balances | Must stay correct under parallel use: no gaps, no negative stock. |
| The audit log | Who did what. Only the app writes it. |
| Secrets | Database connection string, JWT signing key, cookie encryption keys. Never in the repository. |

## Who might try something

- A signed-in user of one company trying to reach another company's data (changing ids in the address or the API).
- A signed-in user trying to do more than their role allows (a storekeeper issuing invoices).
- An anonymous visitor guessing passwords, flooding sign-up, or forging an invitation link.
- A page on another site trying to make a signed-in user's browser post a form (CSRF) or frame the app (clickjacking).
- A visitor of the shared demo company trying to deface it or use it to send invitations.

## Ways in

| Entry point | Who can use it |
|---|---|
| `/api/v1/auth/signup`, `/api/v1/auth/token` | Anyone, rate limited per IP |
| `/api/v1/invitations/accept`, `/{lang}/invitations/accept` | Anyone holding a valid invitation token, rate limited |
| `/{lang}/sign-in`, `/{lang}/sign-up`, `/{lang}/demo` | Anyone, rate limited |
| Every other `/api/v1/...` route | JWT bearer token, then the role's permission |
| Every other `/{lang}/...` screen | Sign-in cookie, then the role's permission, antiforgery on every post |
| `/hubs/alerts` (SignalR) | Sign-in cookie; joins only its own company's group |
| `/health` | Anyone; says healthy or not, nothing else |
| `/openapi/v1.json`, `/api-docs` | Anyone, only when `ApiDocs:Enabled` (Development and the demo); describes the API, gives no access |
| Background job (daily summaries) | No outside input; runs per company inside that company's scope |

## Main risks and what stops them

| Risk | Control | Checked by |
|---|---|---|
| Reading another company's rows | EF Core query filter on every company-owned table, company id taken only from the token or cookie, never from the request | Integration tests per area (another company's ids give 404) |
| Writing into another company | Save interceptor refuses any row whose company differs from the current one | Integration test with a hand-made write |
| Role overreach | Permission check on every controller (`RequirePermission`), fallback policy requires sign-in everywhere | Role tests (403) per area |
| Stale role after a change or removal | Every request re-reads the membership; the cookie is reissued or refused, an old API token is refused | Users tests |
| Password guessing | Identity lockout after 5 failures for 15 minutes, rate limit on sign-in, same timing for unknown emails | Lockout and rate-limit tests |
| Forged or reused invitations | 32 random bytes, only the SHA-256 hash stored, single use, 7-day expiry, revocable; link not sent in Referer | Invitation tests |
| CSRF on screens | Antiforgery tokens on all posts, SameSite=Lax cookie; the API ignores the cookie | Screen tests |
| Script injection | Razor encodes all output; no `Html.Raw` on user data; the alert toasts are built with `textContent` | Code review |
| SQL injection | EF Core queries; the few hand-written statements (taking stock, the demo wipe) use interpolated `ExecuteSqlAsync`, which sends every value as a parameter | Code review |
| Open redirect after sign-in | Only local return URLs are followed | Screen test |
| Two sales of the last unit | Conditional update in the database plus a CHECK that stock is never negative | Parallel tests |
| Invoice number gaps | One counter row per company and year, updated in the issuing transaction | 20 parallel issues test |
| Defacing the shared demo | Team and settings changes off in the demo company; it is wiped and refilled each new day; the demo owner has no password | Demo tests |
| Clickjacking, injected scripts or styles from elsewhere | Content-Security-Policy allowing only this site (inline style attributes allowed for the chart bars), X-Frame-Options SAMEORIGIN, frame-ancestors 'self', nosniff. Fonts are served by the app, so no third-party request at all | Headers test |
| Downgrade to http on the demo | HSTS when running behind the proxy outside Development; the ingress accepts https only | Deploy check |
| Leaked secrets | Secrets come from environment variables or user-secrets; `.env` is ignored by git; examples hold fake values | Review of tracked files |
| Cookie theft over http | Cookie is HttpOnly and SameSite=Lax; Secure whenever the request is https (behind the proxy via forwarded headers) | Proxy test |

## Known gaps

- Rate limits count per IP in memory. Several app instances, or many addresses, get around them. Fine for one demo instance.
- Sign-up answers "email already registered", which tells a visitor that an account exists. Kept for clarity for now (decision pending).
- Anyone with direct database access can edit or delete audit rows; the app itself never does.
- Cookie keys and connection strings are protected by the host (volume or database), not by an extra encryption key.
- The API docs page (`/api-docs`) is served without the CSP, because its viewer runs its own inline script. It holds no data; a token pasted there stays in that browser tab.
- No dependency scanning in CI yet; `dotnet package list --vulnerable --include-transitive` is run by hand (last run 2026-12-18: none found).
