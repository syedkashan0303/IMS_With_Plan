# Technology Stack — Button Company IMS

All versions below are verified from `global.json`, `Directory.Build.props`, `.csproj` files, `appsettings.json`, and `docs/assumptions.md`.

---

## Core Stack

| Layer | Technology | Exact Version / Detail | Source |
|---|---|---|---|
| **SDK** | .NET SDK | `8.0.414` (`rollForward: latestFeature`) | `global.json` |
| **Target Framework** | .NET | `net8.0` (LTS) | `Directory.Build.props` |
| **Backend Web Framework** | ASP.NET Core MVC + Razor Views | `.NET 8` (`Microsoft.AspNetCore.App`) | `IMS.Web.csproj` |
| **Database** | PostgreSQL | `16` (local dev/test) | `README.md`, `docs/assumptions.md` |
| **ORM / DB Provider** | EF Core + Npgsql | `Microsoft.EntityFrameworkCore` `8.0.11`, `Npgsql.EntityFrameworkCore.PostgreSQL` `8.0.10` | `IMS.Service.csproj` |
| **Authentication & Identity** | ASP.NET Core Identity (Cookie Auth) | `Microsoft.AspNetCore.Identity.EntityFrameworkCore` `8.0.11`, `Microsoft.Extensions.Identity.Stores` `8.0.11` | `IMS.Service.csproj`, `IMS.Core.csproj` |
| **Authorization** | Custom Permission Policy Provider & Handler | Claim type `ims.permission`, `IMemoryCache` | `IMS.Web/Authorization/`, `docs/assumptions.md` |
| **Logging** | Serilog | `Serilog.AspNetCore` `8.0.3` (Console + Daily Rolling File `logs/ims-.log`) | `IMS.Web.csproj`, `appsettings.json` |
| **Excel Import/Export** | ClosedXML | `0.104.2` | `IMS.Service.csproj` |
| **PDF Export** | QuestPDF | Planned (not yet added to `.csproj`) | `Claude_Plan.md` |
| **Frontend UI Template** | AdminLTE + Bootstrap | AdminLTE `4.10.4`, Bootstrap `5.3.9` (local in `wwwroot/lib`) | `docs/assumptions.md` |
| **Frontend Libraries** | jQuery, DataTables, Select2, SweetAlert2, Chart.js, Bootstrap Icons | jQuery `3.7.1`, DataTables `2.3.8`, Select2 `4.2.0`, SweetAlert2 `11`, Chart.js, Bootstrap Icons | `wwwroot/lib`, `docs/assumptions.md` |
| **Testing** | xUnit + EF Core InMemory + PostgreSQL Integration DB | `xunit` `2.5.3`, `xunit.runner.visualstudio` `2.5.3`, `Microsoft.NET.Test.Sdk` `17.8.0`, `Microsoft.EntityFrameworkCore.InMemory` `8.0.11`, `coverlet.collector` `6.0.0` | `IMS.Tests.csproj` |
| **Hosting** | TBD (Docker Compose or IIS) | Local dev runs on Kestrel (`http://127.0.0.1:5210`) | `README.md`, `Claude_Plan.md` |

---

## Solution Projects

- `IMS.sln`
  - `src/IMS.Core/IMS.Core.csproj` — Domain entities, enums, constants, exceptions, interfaces, `PagedList`.
  - `src/IMS.Service/IMS.Service.csproj` — `AppDbContext`, EF configurations, migrations, seeders, business services.
  - `src/IMS.Web/IMS.Web.csproj` — MVC controllers, Admin area, Razor views, view models, filters, tag helpers, static assets.
  - `tests/IMS.Tests/IMS.Tests.csproj` — Unit and PostgreSQL integration tests (132 tests across 16 test files).

---

## Commands

### Restore & Tools
```powershell
dotnet restore
dotnet tool restore
```

### Build
```powershell
dotnet build
```

### Run (Development)
```powershell
dotnet run --project src/IMS.Web
```
Default development URL: `http://127.0.0.1:5210`.

### Test
```powershell
dotnet test
```
Integration tests target a dedicated local PostgreSQL database (`IMSDB_Tests`) that is dropped and recreated per run (override via `IMS_TEST_CONNECTION` environment variable).

### EF Core Migrations
```powershell
# Add a migration
dotnet ef migrations add <MigrationName> --project src/IMS.Service --context AppDbContext --output-dir Data/Migrations

# Apply migrations
dotnet ef database update --project src/IMS.Service --context AppDbContext
```
Note: `AppDbContext` also supports automatic startup migration when `Database:ApplyMigrationsOnStartup` is `true` (default in `appsettings.json`).

---

## External Services

- **None currently integrated.** All frontend assets are self-hosted in `src/IMS.Web/wwwroot/lib`, and no external email/SMTP, payment gateway, or cloud storage integrations are configured.

---

## Unknowns (TBD)

- **Production Hosting & Reverse Proxy:** TBD (Docker Compose vs. IIS + HTTPS certificate management).
- **CI/CD Pipeline:** `.github/` exists in the repo, but production deployment workflow is TBD.
- **PDF Library Selection/License:** QuestPDF is planned in `Claude_Plan.md`, license tier confirmation TBD.
- **SMTP / Low-Stock Email Provider:** Planned as SHOULD in `Claude_Plan.md`, provider/config TBD.
