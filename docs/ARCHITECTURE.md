# Architecture

## How a request flows

1. A request reaches a controller in `Rasid.Web` (API under `/api/v1`, screens under `/`). Authentication sets the user, the company (`tid`) and the role.
2. The controller checks the permission, validates the input and calls one use case in `Rasid.Application`.
3. The use case applies the rules from `Rasid.Domain` and saves through EF Core (`Rasid.Infrastructure`), where the company filter and the save interceptor guard every read and write.

## Projects

| Project | Holds | References |
|---|---|---|
| `Rasid.Domain` | Entities and rules: stock cannot go negative, invoice states, VAT per line. No framework packages. | nothing |
| `Rasid.Application` | Use cases and the interfaces they need (`IRasidDb`, `ICurrentTenant`, `TimeProvider`). | Domain |
| `Rasid.Infrastructure` | EF Core and SQL Server, Identity, tokens, PDF, background jobs. | Application |
| `Rasid.Web` | API and MVC controllers, views, SignalR hub, `Program.cs`. | Application, Infrastructure |
| `tests/Rasid.UnitTests` | Domain rules and use cases without a database. | Domain, Application |
| `tests/Rasid.IntegrationTests` | The real host against SQL Server in a container. | Web |

Decision records are in [`docs/decisions`](decisions).

## Data model

Company-owned tables carry `TenantId` and are filtered per company. `Tenants`, `Users` and `TenantMemberships` are global: sign-in reads them before a company is known. Money is `decimal(18,2)`, quantities `decimal(18,3)`, times are UTC.

```mermaid
erDiagram
    Tenants ||--o{ TenantMemberships : has
    Users ||--o| TenantMemberships : "belongs to (one company in v1)"
    Tenants ||--o{ Invitations : sends
    Tenants ||--o{ Warehouses : owns
    Tenants ||--o{ Items : owns
    Tenants ||--o{ Customers : owns
    Tenants ||--o{ DocumentCounters : numbers
    Tenants ||--o{ DailySummaries : "sums up"
    Tenants ||--o{ AuditEntries : records
    Tenants ||--o{ DailySummaries : "summarised in"
    Tenants ||--o{ AuditEntries : records
    Warehouses ||--o{ StockBalances : holds
    Items ||--o{ StockBalances : "stocked as"
    Warehouses ||--o{ StockMovements : "moves in"
    Items ||--o{ StockMovements : "moved as"
    Customers ||--o{ Invoices : billed
    Warehouses ||--o{ Invoices : "ships from"
    Invoices ||--|{ InvoiceLines : contains
    Items ||--o{ InvoiceLines : sold

    Tenants {
        guid Id PK
        string Name
        string Country
        string Currency "ISO 4217"
        decimal VatRate
        string TimeZone "IANA"
        string DefaultLanguage
        bool IsDemo
    }
    Users {
        guid Id PK
        string Email "unique normalized"
    }
    TenantMemberships {
        guid TenantId FK
        guid UserId FK "unique"
        string Role
    }
    Invitations {
        guid Id PK
        guid TenantId FK
        string Email
        string Role
        string TokenHash "unique"
        datetime ExpiresAtUtc
        datetime AcceptedAtUtc
    }
    Warehouses {
        guid Id PK
        guid TenantId FK
        string Code "unique per tenant"
        string Name
        bool IsActive
    }
    Items {
        guid Id PK
        guid TenantId FK
        string Sku "unique per tenant"
        string NameAr
        string NameEn
        string Unit
        decimal SalePrice "includes VAT"
        decimal ReorderLevel
        bool IsActive
    }
    StockBalances {
        guid WarehouseId PK
        guid ItemId PK
        guid TenantId FK
        decimal Quantity "CHECK >= 0"
    }
    StockMovements {
        guid Id PK
        guid TenantId FK
        guid WarehouseId FK
        guid ItemId FK
        decimal Quantity "signed"
        string Type
        string Reference
        guid UserId
        datetime CreatedAtUtc
    }
    Customers {
        guid Id PK
        guid TenantId FK
        string Name
        string Phone
        string TaxNumber
    }
    Invoices {
        guid Id PK
        guid TenantId FK
        string Number "unique per tenant when set"
        guid CustomerId FK "empty for a cash sale"
        guid WarehouseId FK
        string Status
        decimal VatRate
        decimal Subtotal
        decimal Vat
        decimal Total
        datetime IssuedAtUtc
        datetime CancelledAtUtc
    }
    AuditEntries {
        guid Id PK
        guid TenantId FK
        guid UserId "null when nobody signed in"
        string Entity
        string EntityId
        string Label
        string Action
        string Changes "JSON, old and new per field"
        datetimeoffset AtUtc
    }
    DailySummaries {
        guid Id PK
        guid TenantId FK
        date Day "unique per tenant, local calendar"
        decimal SalesTotal
        int InvoiceCount
        int LowStockCount
    }
    InvoiceLines {
        guid Id PK
        guid InvoiceId FK
        guid ItemId FK
        decimal Quantity
        decimal UnitPrice
        decimal VatAmount
        decimal LineTotal
    }
    DocumentCounters {
        guid TenantId PK
        string DocumentType PK
        int Year PK
        int LastNumber
    }
    DailySummaries {
        guid TenantId PK
        date Date PK
        decimal SalesTotal
        int InvoiceCount
        int LowStockCount
    }
    AuditEntries {
        guid Id PK
        guid TenantId FK
        guid UserId
        string Entity
        string EntityId
        string Action
        string Changes "JSON"
        datetime AtUtc
    }
```

## The demo company

`DemoCompany` (Infrastructure) fills the sample company through the same services a person uses, so stock balances, invoice numbers and the audit log are real. To spread the data over the last two weeks it moves a `ShiftableClock` back for each step; the shift lives in the current async flow only, so other requests keep the real time. A SQL Server application lock makes sure two first clicks of the day fill the company once, and the company is marked as filled only after the last row, so a fill that fails half way is redone on the next click. The demo company also has a few rows outside the company filter (`Tenants`, `TenantMemberships`, the demo user), which the wipe deletes by company id.
