# 0006. Invoice numbers from a locked counter row

Date: 2026-12-16
Status: Accepted

## Context
Issued invoices need numbers like `INV-2026-0001`: unique per company, sequential, without gaps, even when many are issued at once.

## Decision
A `DocumentCounters` table with one row per company, document type and year. Issuing an invoice reads and increments the row with `UPDLOCK, ROWLOCK` inside the issue transaction, so the number is only used if the invoice is saved. The year is the company's local year at the moment of issue.

## Alternatives considered
- A SQL Server `SEQUENCE`: fast, but numbers are lost on rollback (gaps) and one sequence per company is awkward.
- `MAX(Number) + 1`: races between parallel requests.

## Consequences
Issuing invoices is serialised per company for the length of the transaction. Fine for this scale; tested with 20 parallel issues.
