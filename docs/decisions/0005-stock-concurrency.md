# 0005. Atomic conditional update for stock balances

Date: 2026-12-16
Status: Accepted

## Context
Two people can sell the last units of an item at the same moment. The balance must never go negative, and two sales that both fit must both succeed.

## Decision
- A `StockBalances` row per item per warehouse holds the current quantity, updated in the same transaction as the movement row.
- Taking stock is one SQL statement: `UPDATE ... SET Quantity = Quantity - @q WHERE ... AND Quantity >= @q`. If it touches no row, there is not enough stock: 409.
- A `CHECK (Quantity >= 0)` constraint backs it up.
- When one operation touches several balances (a transfer, an invoice), it updates them in `(WarehouseId, ItemId)` order, so two operations never wait on each other in opposite orders (deadlock).

## Alternatives considered
- Optimistic concurrency with a row version: correct, but two sales that both fit would conflict and one would have to retry.
- Locking the row first (`UPDLOCK`) then checking in C#: works, but two round trips and longer locks.

## Consequences
409 means a real shortage, never "someone else was saving". The rule is tested with parallel requests against real SQL Server.
