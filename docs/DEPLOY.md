# Deploying the demo to Azure

What runs where is explained in [decision 0009](decisions/0009-demo-hosting.md). These are the steps, in the order they are done.

## 1. Image

CI builds the image on every push to `main` after the tests pass and pushes it to `ghcr.io/amjm123-ayman/rasid-inventory` with two tags: the short commit id and `latest`. The package has to be made public once (GitHub, the package's settings), so Azure can pull it without a password.

## 2. Database

1. Create an Azure SQL Database and apply the free offer to it.
2. When the free allowance runs out: auto-pause until next month (never bill).
3. Server firewall: allow Azure services, so the container can connect. No public IP rules are needed.
4. Use a SQL login made for the app, not the server admin. Its password goes into the container secret below, never into the repository.

## 3. Container app

1. A Container Apps environment on the consumption plan, in the same region as the database.
2. A container app from `ghcr.io/amjm123-ayman/rasid-inventory:<commit>`, 0.5 vCPU and 1 GiB, min replicas 0, max replicas 1.
3. Ingress: external, target port 8080, HTTPS only (insecure connections off).
4. Leave the probes at their TCP default: `/health` queries the database and would keep it awake.
5. Secrets: `db` (the connection string) and `jwt` (32+ random characters).
6. Environment variables:

| Name | Value |
|---|---|
| `ConnectionStrings__Default` | secret `db` |
| `Jwt__SigningKey` | secret `jwt` |
| `Database__MigrateOnStartup` | `true` |
| `DataProtection__InDatabase` | `true` |
| `ForwardedHeaders__Enabled` | `true` |
| `Demo__Enabled` | `true` |
| `ApiDocs__Enabled` | `true` |

## 4. Check

- Open the app URL in a clean browser: the sign-in page shows the demo card.
- The demo button lands on the dashboard with the sample ribbon (the first time takes longer: the database is created and filled).
- The sign-in cookie is marked Secure, and an invite link created in a real sign-up company starts with https.
- Sign out, wait for the app to scale to zero, come back: the sign-in page loads, slower.

## Updating

Push to `main`, wait for CI, then point the container app at the new commit tag (a new revision).
