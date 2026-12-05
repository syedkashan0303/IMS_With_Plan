# Assumptions and decisions — Phase 1

This document records the decisions taken while implementing Phase 1 of `Claude_Plan.md`, especially
where the plan was ambiguous or a referenced document was not available.

## Source documents

- `Claude_Plan.md` is the source of truth, including the permission catalog and the role matrix in §8.1.
- `detail.md` was referenced in the task description but does not exist in the repository. Permission
  names, role matrices and module URLs therefore follow `Claude_Plan.md`.

## Runtime and tooling

- The machine has .NET SDK 8.0.414 and 9.0.315, but no .NET 10. The solution targets `net8.0` (LTS) and
  `global.json` pins `8.0.414` with `rollForward: latestFeature`.
- A PostgreSQL server is listening on `127.0.0.1:5432`. The local development database is `IMSDB`
  (user `postgres`, password `sa`); `dotnet ef database update --project src/IMS.Service --context
  AppDbContext` created the database and applied `InitialCreate` (12 tables). `psql` is not installed, so
  schema checks are run through Npgsql from the application.
- `gh` CLI was not available. AdminLTE 4.10.4, Bootstrap 5.3.9, Bootstrap Icons, DataTables 2.3.8,
  Select2 4.2.0, SweetAlert2 11 and jQuery 3.7.1 were downloaded with npm into a temporary folder
  (outside the solution) and the required files were copied to `src/IMS.Web/wwwroot/lib`. The
  `ColorlibHQ/adminlte-aspnet` sample repository was not cloned; only AdminLTE assets are used, not its
  project structure.

## Architecture

- Layering is nopCommerce style (`Core` → `Service` → `Web`), not Clean Architecture. `IMS.Core` has no
  dependency on EF Core or ASP.NET Core Identity server packages; it only references
  `Microsoft.Extensions.Identity.Stores` for the `User`/`Role` base classes.
- Entities are plain classes without EF attributes; all mapping lives in `IEntityTypeConfiguration<T>`
  classes in `IMS.Service/Data/Configuration`.
- Services return DTO records (`UserListItem`, `RoleListItem`, …) so views never receive entities.

## Permissions and roles

- Permissions are stored twice by design:
  - `Permissions` is a catalog table used to render the permission tree and to validate names.
  - Actual grants are Identity role claims (`ims.permission`) on the role, read on every request through
    `IPermissionService` (memory cache with a version key, invalidated after role changes). This avoids
    stale permission claims inside the auth cookie.
- Permissions added beyond the explicit list in the plan, because the corresponding screens need them:
  - `Dashboard.View` — dashboard access.
  - `Roles.Manage` — separate from `Users.Manage` so role administration can be delegated.
  - `LoginHistory.View` — read-only login history screen.
  - `Masters.Suppliers.Manage` and `Masters.Customers.Manage` — supplier/customer maintenance used by
    purchase and sales officers.
- Role matrix interpretation:
  - `Manager`: all `*.View` permissions, plus `Purchase.Approve`, `Sales.Confirm`, `Reports.ViewCost`.
  - `Viewer`: `Dashboard.View` + `Reports.View` (no master data).
  - The remaining roles follow the responsibilities described in the plan.
- The `Admin` role always keeps `Users.Manage` and `Roles.Manage`; the service re-adds them when
  permissions are saved, so the system cannot lock itself out. The Admin role cannot be renamed or
  deleted, and no seeded (system) role can be deleted.

## Security

- Cookie authentication: HTTP-only, `SameSite=Lax`, secure when the request is HTTPS, 8-hour sliding
  expiration.
- Lockout: 5 failed attempts, 15-minute lockout. Every attempt is written to `LoginHistory`.
- Anti-forgery: `AutoValidateAntiforgeryTokenAttribute` is registered globally and explicit
  `[ValidateAntiForgeryToken]` attributes are kept on POST actions. JavaScript DataTables requests send
  the token from the page's hidden input.
- Must-change-password is carried as a cookie claim and enforced by `MustChangePasswordFilter`; the
  cookie is re-issued after a successful change.
- Data Protection keys are persisted to `App_Data/keys` so restarts do not invalidate sessions.

## UI

- AdminLTE 4 uses Bootstrap 5; the layout classes are `app-wrapper`, `app-header`, `app-sidebar`,
  `app-main`, `small-box`, `nav sidebar-menu`, etc.
- "Toastr or SweetAlert2" was implemented as SweetAlert2 for confirmations plus Bootstrap 5 toasts for
  server-side success/error messages (rendered from TempData).
- DataTables run in server-side mode via POST, with the standard `draw/start/length/search/order` form
  keys. Only `fullName`, `userName`, `email` (users) and `name` (roles) are sortable server-side; other
  columns are intentionally marked non-orderable rather than silently ignored.
- The permission tree uses grouped checkboxes with a per-module master checkbox (indeterminate state
  supported).

## Placeholder modules

Every module that is not part of the current deliverable has a real controller/route with its own
`[HasPermission]` attribute and renders a shared "coming in a later phase" page:
`/Inventory/StockOnHand`, `/Inventory/Adjustments`, `/Inventory/Transfers`, `/Purchase/Orders`,
`/Sales/Orders`, `/Production/Orders`, `/Reports/Index`, `/Admin/Settings`.
Suppliers, customers and opening stock are implemented and no longer use the placeholder page. This keeps
the menu, routes and permission checks real, so later deliverables only replace the action bodies.

## Master data (D3)

- Units of measure are a flat list (Pcs, Dozen, Gross, Kg, Gram, Carton, Box, Roll, Meter) seeded on
  startup. Conversions are per item (`ItemUoms.FactorToBase`), as in §5.2 of the plan.
- The base unit always converts with factor 1: the item service forces that row (adding it when the form
  leaves it out), so stock math never depends on the form. A different factor entered for the base unit
  is ignored instead of failing the save.
- An item stores its base, purchase and sales units; purchase and sales are optional and only defaults
  for documents (stock stays in the base unit).
- `Items.Code`, unit, category and warehouse names have filtered unique indexes
  (`"IsDeleted" = false`), so a soft deleted record does not block re-use of its code or name.
- Deleting a unit that is used as a default unit or in a conversion is rejected; deleting a category
  with items or sub-categories is rejected.
- The item code uniqueness is also checked in the service, so users see a friendly message instead of a
  database exception.

## Inventory and stock (D5)

- The stock ledger (`StockMovements`) is append-only: rows are inserted by `StockService` and never
  updated or deleted. Corrections are opposite movements. The ledger uses a `long` key (plan §5.3) and
  does not derive from `BaseEntity`, because soft delete does not apply to history.
- `StockBalances` holds one row per item and warehouse (unique index). `Version` is an optimistic
  concurrency token. `StockService.PostAsync` stages the ledger row and balance change; the caller owns
  the transaction and calls `SaveChanges`.
- Weighted average follows plan §6.3 exactly: stock in recalculates the average (resetting when the old
  quantity is zero or negative); stock out uses the current average without changing it.
- Negative stock is blocked unless the `Inventory.AllowNegativeStock` setting is true.
- Opening stock posts only positive quantities with today's date (no backdating). Once an item has an
  opening movement in a warehouse it cannot be posted again there; later corrections use a stock
  adjustment (D6). Posting is one transaction: if any line fails, the whole entry is rolled back.
- Movement dates are stored as PostgreSQL `date`; quantities and costs use `numeric(18,4)`.
- Stock and opening stock tests run against a real local PostgreSQL database (`IMSDB_Tests`) that is
  recreated on every test run, so transactions, the unique balance index and concurrency behave as in
  production.

## Development configuration

`src/IMS.Web/appsettings.Development.json` contains local development defaults
(`Host=127.0.0.1;Port=5432;Database=IMSDB;Username=postgres;Password=sa`, admin
`admin` / `Admin@12345`). These are development-only values; the base `appsettings.json` contains empty
placeholders and production secrets must come from user-secrets or environment variables.
