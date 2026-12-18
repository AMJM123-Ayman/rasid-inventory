# Deploying the demo

The demo runs on the MonsterASP.NET free plan ([decision 0010](decisions/0010-demo-on-shared-hosting.md)). These are the steps, in the order they are done. The Azure route it replaced is in [decision 0009](decisions/0009-demo-hosting.md).

## 1. Website and database (once)

1. Control panel: a new website on the Free plan, free subdomain `rasid-inventory.runasp.net`, EU datacenter, no example application.
2. Scripting: ASP.NET bitness 64-bit (QuestPDF ships 64-bit native libraries).
3. A new database on the Free plan: SQL Server, default collation.
4. HTTPS: a Let's Encrypt certificate for the domain, and HTTPS redirect on.

## 2. Settings (once)

Scripting, then Environment variables. These belong to the application pool, so uploading new files never touches them.

| Name | Value |
|---|---|
| `ConnectionStrings__Default` | the .NET connection string from the database's page, with `TrustServerCertificate=True` |
| `Jwt__SigningKey` | 32 or more random characters |
| `Database__MigrateOnStartup` | `true` |
| `DataProtection__InDatabase` | `true` |
| `Demo__Enabled` | `true` |
| `ApiDocs__Enabled` | `true` |
| `DOTNET_gcServer` | `0` |

A random key, copied to the clipboard without being shown:

```powershell
$b = New-Object byte[] 48; [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($b); [Convert]::ToBase64String($b) | Set-Clipboard
```

Then restart the application from the same page.

## 3. Publish and upload (every update)

```powershell
dotnet publish src/Rasid.Web -c Release -r win-x64 --self-contained false -o publish
```

Delete `publish/appsettings.Development.json` and the `.pdb` files. The file manager takes one file of up to 10 MB per upload, so zip the three `questpdf_*` files on their own and everything else in a second zip. Upload both into `wwwroot` and unzip each there, with "overwrite" and "restart application pool" ticked. Delete the zips afterwards.

## 4. Check

- `https://rasid-inventory.runasp.net/health` answers `Healthy`.
- In a clean browser the sign-in page shows the demo card, and the demo button lands on the dashboard with the sample ribbon (the first time takes longer: the database is created and filled).
- An issued invoice downloads as a PDF.
- `/api-docs` lists the API.
- Resources in the control panel: no application pool recycles for exceeding memory.
