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
- A PostgreSQL server is listening on `127.0.0.1:5432`, but it rejected the configured development
  credentials (`postgres` / `postgres`) with SQLSTATE 28P01 and `psql` is not installed, so
  `dotnet ef database update` could not be executed. `InitialCreate` was generated successfully and
  `dotnet ef migrations script --idempotent` produces valid PostgreSQL DDL (12 tables). Running the
  migration against a real database remains a manual step once working credentials are configured.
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

Every module that is not part of Phase 1 has a real controller/route with its own `[HasPermission]`
attribute and renders a shared "coming in a later phase" page:
`/Masters/Items`, `/Masters/Suppliers`, `/Masters/Customers`, `/Inventory/StockOnHand`,
`/Purchase/Orders`, `/Sales/Orders`, `/Production/Orders`, `/Reports/Index`, `/Admin/Settings`.
This keeps the menu, routes and permission checks real, so Phase 2 only replaces the action bodies.

## Development configuration

`src/IMS.Web/appsettings.Development.json` contains local development defaults
(`Host=127.0.0.1;Port=5432;Database=ims_dev;Username=postgres;Password=postgres`, admin
`admin` / `Admin@12345`). These are development-only values; the base `appsettings.json` contains empty
placeholders and production secrets must come from user-secrets or environment variables.
