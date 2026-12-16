# 0001. Four projects: Domain, Application, Infrastructure, Web

Date: 2026-12-16
Status: Accepted

## Context
The app has real business rules (a stock ledger that cannot go negative, invoice states, VAT) and around 13 tables. My usual shape for this size is three projects: Domain, Infrastructure, Web.

## Decision
Add a fourth project, `Application`, between Domain and Infrastructure. It holds the use cases (post a stock movement, issue an invoice) and the small interfaces they need: the current company, the clock and the database context.

References point inward: Web uses Application and Infrastructure, Infrastructure uses Application, Application uses Domain. Domain references no framework package.

## Alternatives considered
- Three projects, with use cases inside Web: less ceremony, but the use cases could then only be tested through HTTP.
- Generic repositories over EF Core: they hide `Include`, projections and `AsNoTracking`. Use cases talk to EF Core through one `IMizanDb` interface instead.

## Consequences
One extra project to navigate. Use cases can be unit-tested without a web host. Architecture tests can check the reference direction.
