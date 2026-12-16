# 0004. Shared database, TenantId on every company row

Date: 2026-12-16
Status: Accepted

## Context
Many companies use one app. A company must never see or change another company's data.

## Decision
One database and one schema. Every company-owned table has a non-null `TenantId`.
- The company comes only from the signed-in user's token (`tid` claim), through a scoped `ICurrentTenant`. Never from a body, query or route.
- An EF Core query filter on every company-owned entity hides other companies' rows. With no company in context the filter matches nothing.
- A save interceptor fills `TenantId` on new rows and refuses to add, change or delete a row of another company.
- Another company's record answers 404, the same as a record that does not exist.
- Integration tests try to break each of these.

## Alternatives considered
- A database per company: strong isolation, but migrations and hosting multiply. Not worth it for a demo with small companies.
- Filter only in the service code: one forgotten `Where` leaks data.

## Consequences
Code that must cross companies (the nightly job) lifts the filter on purpose, by name, in a small scope.
