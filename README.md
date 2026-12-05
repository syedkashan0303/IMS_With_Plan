# Button Company IMS

Inventory Management System for a button manufacturing company. This repository is a work-in-progress
implementation of `Claude_Plan.md`: the application shell, authentication, users, roles/permissions,
master data and imports (Phase 1) plus the inventory core — append-only stock ledger, weighted average
cost and opening stock (D5). Purchase, sales, production and reports follow in later phases.

The design follows `Claude_Plan.md` (the source of truth), using a nopCommerce-style layered layout
instead of Clean Architecture.

## Technology

- .NET 8 (ASP.NET Core MVC + Razor views)
- ASP.NET Core Identity with custom `User` / `Role` entities (integer keys), cookie authentication
- PostgreSQL 16 with EF Core 8 / Npgsql
- AdminLTE 4 + Bootstrap 5, DataTables (server-side), Select2, SweetAlert2, Bootstrap Icons
- Serilog (console + rolling file)
- xUnit tests

## Solution structure

```
IMS.sln
global.json                     .NET SDK pin (8.0.414, rollForward latestFeature)
Directory.Build.props           shared build settings (nullable, implicit usings, warnings)
src/
  IMS.Core/                     entities, enums, constants, interfaces, no dependencies
  IMS.Service/                  EF Core DbContext, configurations, migrations, data seeder, services
  IMS.Web/                      MVC controllers, views, view models, filters, tag helpers, menu
tests/
  IMS.Tests/                    xUnit tests for permissions, authorization and seeding
```

Dependency direction: `IMS.Web` → `IMS.Service` → `IMS.Core`. The web project never touches
`AppDbContext` directly; controllers call services only.

## Prerequisites

- .NET SDK 8.0 (or newer patch of .NET 8)
- PostgreSQL 16 (or 14/15) reachable from the machine
- `dotnet-ef` tool (a local tool manifest is included: `dotnet tool restore`)

## Setup

1. **Restore packages and tools**

   ```bash
   dotnet restore
   dotnet tool restore
   ```

2. **Configure the database connection and seed administrator**

   Development defaults are in `src/IMS.Web/appsettings.Development.json`. For anything other than local
   development, keep secrets out of source control using user-secrets:

   ```bash
   dotnet user-secrets --project src/IMS.Web set "ConnectionStrings:DefaultConnection" "Host=127.0.0.1;Port=5432;Database=IMSDB;Username=postgres;Password=sa"
   dotnet user-secrets --project src/IMS.Web set "SeedAdmin:Email" "admin@yourcompany.com"
   dotnet user-secrets --project src/IMS.Web set "SeedAdmin:UserName" "admin"
   dotnet user-secrets --project src/IMS.Web set "SeedAdmin:Password" "ChangeMe@12345"
   ```

   If `SeedAdmin:Password` is not configured the administrator is not created (a warning is logged).

3. **Create the database schema**

   ```bash
   dotnet ef database update --project src/IMS.Service --context AppDbContext
   ```

   All migrations under `src/IMS.Service/Data/Migrations` are applied by this command. The service
   project has the design-time factory, so `--startup-project` is not required (and the web project does
   not need the EF Core Design package). Alternatively let the application apply migrations on start
   (`Database:ApplyMigrationsOnStartup`, default `true`).

4. **Run**

   ```bash
   dotnet run --project src/IMS.Web
   ```

   The development profile listens on `http://127.0.0.1:5210`.

5. **Sign in**

   The seeder creates the administrator from configuration and forces a password change on first sign-in.
   With the development defaults: user `admin` (or `admin@buttoncompany.local`), password `Admin@12345`.

## What Phase 1 includes

- AdminLTE 4 application shell: collapsible sidebar built from a menu service, top bar with user menu,
  page header with breadcrumb, toast container.
- Cookie authentication with lockout (5 failures → 15 minutes), password policy, forced password change.
- Permission-based authorization (`[HasPermission("Users.Manage")]`) backed by role claims stored in the
  database and checked by a custom policy provider/authorization handler. Menu items are hidden when the
  user lacks the permission, and every URL is also protected on the server.
- User management: list (server-side DataTable, search/filter), create, edit, activate/deactivate,
  assign roles, reset password.
- Role management: list, create, edit with a permission checkbox tree grouped by module, delete (system
  roles are protected, the Admin role always keeps user/role management).
- Login history and audit log (read-only, filterable). The audit trail is written automatically by the
  `AppDbContext` save override with old/new JSON values.
- Dashboard with four KPI placeholders and placeholder pages for every module not delivered yet, each
  protected by its permission.
- Master data (D3): units of measure, item categories (optional parent), warehouses and items with a
  per-item unit conversion grid (Pcs = 1, Dozen = 12, Gross = 144). Stock is always kept in the item
  base unit; the purchase and sales units are only defaults for documents.
- Suppliers and customers (D4) with credit limit, payment terms and opening balances, plus Excel import
  of items, suppliers and customers.
- Inventory core (D5): an append-only stock ledger (`StockMovements`) and weighted-average balances
  (`StockBalances`) that only `StockService` may change. One-time opening stock entry per item and
  warehouse, server-side validation, negative-stock protection (setting) and optimistic concurrency.
  Stock on Hand, adjustments, transfers and ledger reports follow in D6.
- Seed data: 8 roles, the permission catalog and role matrix from `Claude_Plan.md` §8.1, application
  settings, the default units of measure and the initial administrator.
- Tests covering the policy provider, authorization handler, permission service/cache, the seeder and the
  unit conversion rules (including 1 Gross = 144 Pcs).

## Tests

```bash
dotnet test
```

The stock and opening stock tests are integration tests: they run against a dedicated local PostgreSQL
database (`IMSDB_Tests`) that is dropped and recreated automatically on each run (migrations applied).
Override the target with the `IMS_TEST_CONNECTION` environment variable if needed. The developer
database `IMSDB` is never touched by tests.

## Notes and limitations

- All four migrations (`InitialCreate`, `AddMasters`, `AddSuppliersAndCustomers`, `AddStockLedger`) were
  applied to the local `IMSDB` database during development; run step 3 on any other database before
  using the application.
- AdminLTE 4 and the front-end libraries were downloaded with npm (see `docs/assumptions.md`) and copied
  into `src/IMS.Web/wwwroot/lib`. The AdminLTE ASP.NET sample repository was not used.
- See `docs/assumptions.md` for decisions taken where the plan was ambiguous.
