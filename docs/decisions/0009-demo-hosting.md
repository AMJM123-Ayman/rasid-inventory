# 0009: Hosting the live demo

Date: 2026-12-18. Status: hosting replaced by [0010](0010-demo-on-shared-hosting.md) the same day (Azure needs a payment card). The parts about the app itself still apply.

## Context

The demo needs ASP.NET Core 11, SQL Server and a background job, for no money or close to none, and it is opened a few times a week by people reviewing the project.

## Decision

- Azure SQL Database free offer for the database (a monthly allowance of compute and 32 GB, set to pause rather than bill when the allowance runs out).
- Azure Container Apps (consumption plan, scale to zero) for the app, from the image CI pushes to the GitHub Container Registry. The free monthly grant covers a demo that is idle most of the time.
- The app's own Docker image, so the .NET version the host offers does not matter.

## Consequences

- The first request after an idle spell waits for a container to start and the database to resume.
- In-process timers do not run while the app is scaled to zero. The demo reset therefore runs on the demo button's click when the company was filled on an earlier day, and the daily summary job already catches up at start-up.
- A new container has no disk from before, so cookie keys are kept in the database (`DataProtection:InDatabase`).
- HTTPS ends at the Container Apps ingress; the app trusts its forwarded headers (`ForwardedHeaders:Enabled`). The container has no other way in.
- The demo database applies migrations at start-up. It holds only sample data, so this is accepted here; a real database gets a reviewed script.
- Container probes stay TCP: `/health` queries the database and would keep it awake.

## Rejected

- A small VPS with SQL Server in Docker: runs exactly like local Docker, but costs every month and SQL Server needs a few GB of memory.
- Free shared .NET hosts: no confirmation found that they run .NET 11.
