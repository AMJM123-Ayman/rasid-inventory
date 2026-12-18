# 0010: Live demo on free shared .NET hosting

Date: 2026-12-18. Status: accepted. Replaces the hosting part of [0009](0009-demo-hosting.md).

## Context

Decision 0009 picked Azure Container Apps and Azure SQL. Opening an Azure account needs a payment card, and the free account stops after 30 days unless it moves to pay as you go. The demo has to stay up for months for nothing.

MonsterASP.NET has a free plan with no card: one ASP.NET Core site (256 MB of memory, 5 GB of disk) and one SQL Server database (1 GB), on a free `runasp.net` subdomain with a Let's Encrypt certificate. Its .NET 11 page says the free plan runs .NET 11 apps.

## Decision

- The demo runs at `https://rasid-inventory.runasp.net` on that free plan: IIS, in-process hosting, 64-bit application pool.
- The app is published framework-dependent for `win-x64` (`dotnet publish -c Release -r win-x64 --self-contained false`) and uploaded through the control panel's file manager.
- Settings and secrets are application pool environment variables set in the control panel, never files in the repository or in the upload.
- Workstation garbage collection (`DOTNET_gcServer=0`), to stay inside 256 MB.

## Consequences

- What 0009 says about the app itself still holds: the demo is refilled on the first click of a new day, cookie keys live in the database, migrations run at start-up on this sample-only database.
- IIS may stop the application pool when the site is idle, so the first visit after a quiet spell is slower.
- No forwarded headers: IIS ends HTTPS itself and the app sees the real scheme, so `ForwardedHeaders:Enabled` stays off. HTTPS redirection is done by the host.
- Deploying is by hand (publish, upload, unzip), not from CI. The Docker image CI pushes stays the way to run the app anywhere else.
- The free plan comes with no guarantees. If it goes, the Docker image and 0009's Azure steps are the fallback.
