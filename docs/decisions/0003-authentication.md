# 0003. ASP.NET Core Identity, JWT for the API, cookie for the screens

Date: 2026-12-16
Status: Accepted

## Context
Two kinds of callers: API clients (tests, Postman, a future mobile app) and the browser screens.

## Decision
- ASP.NET Core Identity stores users and hashes passwords.
- The API issues short-lived JWT access tokens (60 minutes) with the claims `sub` (user), `tid` (company) and `role`. The signing key comes from configuration, at least 32 bytes, checked at start-up.
- The MVC screens use a secure, HttpOnly cookie, added with the screens.
- Sign-in, sign-up and invitation acceptance are rate-limited per IP.

## Alternatives considered
- Cookie for everything: simpler, but awkward for non-browser clients.
- Refresh tokens: not needed for v1; the client signs in again after an hour.

## Consequences
Two authentication schemes in one app; each endpoint group names the one it uses. A role change takes effect when the next token is issued (at most an hour later).
