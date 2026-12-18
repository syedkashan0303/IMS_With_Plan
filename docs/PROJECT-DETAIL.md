# Project Detail — Button Company Inventory Management System (IMS)

> **Source of truth for planning:** `Claude_Plan.md`  
> **End-to-end flow reference:** `docs/complete-flow.md`  
> **Phase 1 assumptions:** `docs/assumptions.md`

---

## Project Idea and Goal

An Inventory Management System (IMS) for a button manufacturing company. The company purchases raw materials (resin, dye, thread, packaging), manufactures or assembles finished buttons via Bills of Materials (BOMs) and Production Orders, tracks warehouse stock with weighted-average costing, and sells finished goods to customers with deliveries, invoices, and payments.

**Primary goals:**
1. Real-time, item-wise and warehouse-wise stock availability and valuation.
2. End-to-end traceability across Purchase (PO → GRN → Payment), Production (BOM → Production Order → Material Issue → Output), and Sales (SO → Delivery → Invoice → Payment).
3. Single-source-of-truth append-only stock ledger (`StockMovements`) whose sum always matches `StockBalances`.
4. Role- and permission-based access control, automatic audit trail, live dashboard KPIs/charts, and operational/financial reports.

---

## Scope

### In Scope
- **Security & Admin:** Cookie authentication, 5-attempt lockout (15 min), forced first-login password change, 8 seeded roles, permission-based authorization (`[HasPermission]`), Users/Roles management, Login History, automatic entity Audit Log, Settings & Document Sequences.
- **Master Data:** Units of Measure (UoM), hierarchical Item Categories, Warehouses (`RawMaterialStore`, `WIP`, `FinishedGoods`, `Scrap`), Items with per-item UoM conversion factors, Suppliers, Customers, and Excel bulk import (ClosedXML).
- **Inventory Core:** Append-only `StockMovements`, `StockBalances` with Weighted Average Cost (WAC) and optimistic concurrency (`Version`), Opening Stock, Stock Adjustments, Stock Transfers, Stock on Hand, Stock Ledger, Low Stock alerts, Finished/Raw Material separation.
- **Purchasing:** Purchase Orders (draft, approve, partial/full receive, close, cancel, print), Goods Receipt Notes (GRN) with over-receipt tolerance and freight/expense landed-cost distribution, Expense Types, PO Payments, Supplier Payments & Ledger, dual/foreign currency support.
- **Production:** Versioned BOMs (single active BOM per finished item, immutable once used, unique-product filter on BOM create, recursive multi-level BOM explosion with scrap % and cycle detection, visual BOM & Explosion UI), Production Orders (simplified 3-state workflow: `Planned` → `InProgress` with BOM raw material stock validation in source warehouse → `Completed` with scrap-absorbed unit cost, yield/variance).
- **Sales:** Sales Orders (credit limit & FG shortfall checks, foreign currency support, readonly creation `OrderDate`, live UoM-based price auto-recalculation, direct Produce shortcut), Deliveries (`CostAtSale` capture), 1-click Invoices, parent-invoice / child-payment partial installments (with note & optional `NextPaymentDate` follow-up) directly on `InvoiceDetails`, Customer Payments & Ledger.
- **Dashboard:** Dynamic interactive dashboard with async widgets, KPIs, and Chart.js visualizations.
- **Remaining Planned Scope (not yet implemented):**
  - Purchase & Sales Returns (standalone return documents/UI).
  - 11 Core Reports (`/Reports`, `/Reports/Profit`) with Excel (ClosedXML) & PDF (QuestPDF) exports.
  - Admin Settings UI (`/Admin/Settings`) and Stock Consistency Check tool.
  - Production deployment (Docker/IIS HTTPS), automated backup/restore verification, and UAT.

### Current Status Snapshot (2026-12-19)
- **Build & Tests:** Solution builds cleanly (0 errors); **134/134** automated tests passing across **18** test files (`IMSDB_Tests`).
- **Database:** **15** EF Core migrations in `src/IMS.Service/Data/Migrations`, all applied through `20261218190927_AddCustomerPaymentNextPaymentDate`. *(Note: `ProductionOrders.Status` is stored as string; if any legacy dev DB row still has `Released` or `Cancelled`, migrate it to `Planned` before viewing.)*
- **UI & Shell:** Sidebar includes a single desktop hamburger toggle (`sidebar-mini sidebar-without-hover`), 2-second delayed hover-open (`site.js` line 1205), `localStorage` persistence, and per-view Bootstrap Icons (`MenuService.cs`).
- **Next Up (for next session):** Choose from **Reports & Exports (`/Reports`)**, **Admin Settings UI (`/Admin/Settings`) & Stock Consistency Check**, or **Purchase/Sales Returns**.

### Out of Scope
- Full double-entry accounting (General Ledger, journal entries, trial balance). Receivables/Payables are tracked at sub-ledger level only.
- Payroll, mobile app, multi-company, multi-branch, and e-commerce integration.

---

## Confirmed Requirements

1. **Layered nopCommerce-style Architecture:** `IMS.Web` → `IMS.Service` → `IMS.Core`. Controllers never access `AppDbContext` directly; all business logic lives in `IMS.Service`.
2. **Stock Integrity:** Only `StockService` may mutate `StockBalances` and insert into `StockMovements` (append-only; corrections use reversing movements).
3. **Unit of Measure:** All stock quantities and costs are stored in the item's `BaseUom`. Purchase/Sales UoMs are document defaults converted via `ItemUoms.FactorToBase` (e.g., `Pcs = 1`, `Dozen = 12`, `Gross = 144`).
4. **Transactional Posting:** Document postings (GRN, Delivery, Production Issue/Completion, Adjustments, Transfers) execute inside a database transaction.
5. **Document Immutability:** Posted/confirmed documents are not edited; they are cancelled/reversed via offsetting movements.
6. **Permission Enforcement:** Both server-side (`[HasPermission("...")]` + `PermissionAuthorizationHandler`) and UI sidebar menu / `PermissionTagHelper` enforce permissions dynamically from role claims via `IPermissionService` (memory-cached with version invalidation).
7. **Admin Safety:** The `Admin` role cannot be renamed or deleted, and `Users.Manage` + `Roles.Manage` are always retained on `Admin`. Seeded system roles cannot be deleted.
8. **Automatic Auditing:** `AppDbContext` automatically records `AuditLogs` with old/new JSON snapshots on `SaveChanges`/`SaveChangesAsync`.

---

## Missing Details

- **Deployment target & production hosting:** Final choice between Docker Compose vs. IIS and HTTPS certificate setup is TBD.
- **PDF export library licensing:** QuestPDF is planned in `Claude_Plan.md` for PO/Invoice/Report PDF exports; license terms and exact package addition are TBD (not yet added to `.csproj`).
- **Direct GRN without PO & Credit-limit override permission:** Noted as minor gaps in `docs/complete-flow.md`; exact business rules for standalone GRN and credit-limit override approval are TBD.
- **Backup & retention schedule:** Automated PostgreSQL backup schedule and retention policy for production are TBD.

---

## Decisions

| Decision | Rationale | Reference |
|---|---|---|
| **.NET 8 (`net8.0`) instead of .NET 10** | Machine has .NET SDK 8.0.414; LTS support and stability. | `global.json`, `docs/assumptions.md` |
| **PostgreSQL 16 + EF Core 8 (`Npgsql`)** | Open-source, reliable, full EF Core support. | `IMS.Service.csproj`, `docs/assumptions.md` |
| **nopCommerce-style 3-project layering (`Core` / `Service` / `Web`)** | Simpler and faster to build than Clean Architecture for a modular monolith. | `README.md`, `docs/assumptions.md` |
| **Permissions in catalog table + Identity role claims (`ims.permission`)** | Avoids stale claims in auth cookies; cache invalidated on role edits. | `docs/assumptions.md` |
| **AdminLTE 4 + Bootstrap 5 local assets in `wwwroot/lib`** | Downloaded via npm and copied locally; no external CDN dependency at runtime. | `docs/assumptions.md` |
| **SweetAlert2 + Bootstrap 5 Toasts** | Confirmations via SweetAlert2, server-side `TempData` feedback via Bootstrap toasts. | `docs/assumptions.md` |
| **Dark mode & standardized numeric formatting** | Added across UI for usability and consistent decimal/currency display. | Commits `52df66d`, `c349608` |

---

## Module Map

### 1. Security, Users, Roles & Auditing
- **Purpose:** Authentication, forced password change, RBAC, login history, and entity audit trail.
- **Key files:**
  - Entities: `src/IMS.Core/Domain/Users/User.cs`, `Role.cs`; `Security/Permission.cs`; `Auditing/AuditLog.cs`, `LoginHistory.cs`
  - Services: `src/IMS.Service/Security/AuthService.cs`, `PermissionService.cs`, `RoleService.cs`, `UserService.cs`; `Logging/AuditService.cs`
  - Web: `src/IMS.Web/Controllers/AccountController.cs`, `src/IMS.Web/Areas/Admin/Controllers/{Users,Roles,AuditLog,LoginHistory}Controller.cs`, `src/IMS.Web/Authorization/`
- **Main flows:** Sign-in with lockout → forced password change on first login → permission-gated routes & menus → automatic audit logging on `AppDbContext` save.
- **Data owned:** `AspNetUsers`, `AspNetRoles`, `AspNetRoleClaims`, `Permissions`, `AuditLogs`, `LoginHistory`.
- **Dependencies:** ASP.NET Core Identity, EF Core, `IMemoryCache`.

### 2. Configuration & Seeders
- **Purpose:** System settings, sequential document numbering, and initial/demo data seeding.
- **Key files:**
  - Entities: `src/IMS.Core/Domain/Configuration/Setting.cs`, `DocumentSequence.cs`
  - Services: `src/IMS.Service/Configuration/SettingService.cs`, `DocumentSequenceService.cs`
  - Data: `src/IMS.Service/Data/AppDbContext.cs`, `DataSeeder.cs`, `DemoDataSeeder.cs`
  - Web (placeholder): `src/IMS.Web/Areas/Admin/Controllers/SettingsController.cs`
- **Data owned:** `Settings`, `DocumentSequences`.

### 3. Master Data & Import
- **Purpose:** Manage UoMs, categories, warehouses, items (with UoM conversions), suppliers, customers, and bulk Excel import.
- **Key files:**
  - Entities: `src/IMS.Core/Domain/Masters/{UnitOfMeasure,ItemCategory,Warehouse,Item,ItemUom,Supplier,Customer}.cs`
  - Services: `src/IMS.Service/Masters/{Uom,ItemCategory,Warehouse,Item,Supplier,Customer,MasterImport}Service.cs`
  - Web: `src/IMS.Web/Controllers/MastersController.cs`
- **Dependencies:** ClosedXML (for Excel import).

### 4. Warehouse Inventory Core
- **Purpose:** Single source of truth for stock quantities, weighted-average cost, opening stock, adjustments, transfers, and inventory reports.
- **Key files:**
  - Entities: `src/IMS.Core/Domain/Inventory/{StockMovement,StockBalance,StockAdjustment,StockAdjustmentLine,StockTransfer,StockTransferLine}.cs`
  - Services: `src/IMS.Service/Inventory/{Stock,OpeningStock,StockAdjustment,StockTransfer,InventoryReport}Service.cs`
  - Web: `src/IMS.Web/Controllers/InventoryController.cs`
- **Main flows:** All stock mutations go through `StockService`; supports Raw Material vs. Finished Goods separation and negative-stock policy.
- **Dependencies:** `Masters`, `DocumentSequenceService`, `SettingService`.

### 5. Purchase (Procure-to-Pay)
- **Purpose:** Manage Purchase Orders, Goods Receipt Notes (with freight/expense landed cost), Expense Types, PO Payments, Supplier Payments, and Supplier Ledger, including dual/foreign currency support.
- **Key files:**
  - Entities: `src/IMS.Core/Domain/Purchase/{PurchaseOrder,PurchaseOrderLine,PurchaseOrderPayment,GoodsReceipt,GoodsReceiptLine,GoodsReceiptExpense,ExpenseType,SupplierPayment,SupplierPaymentAllocation}.cs`
  - Services: `src/IMS.Service/Purchase/{PurchaseOrder,GoodsReceipt,ExpenseType,SupplierPayment}Service.cs`
  - Web: `src/IMS.Web/Controllers/PurchaseController.cs`
- **Dependencies:** `StockService`, `Masters` (Suppliers, Items, Warehouses), `DocumentSequenceService`.

### 6. Production (BOM & Manufacturing)
- **Purpose:** Manage versioned Bills of Materials (with unique-product filtering on create), multi-level BOM explosion with visual component tree, scrap %, cycle detection, and stock coverage bars, and Production Orders (`Planned` → `InProgress` with BOM raw material stock check → `Completed` with material issue/return and scrap-absorbed unit cost).
- **Key files:**
  - Entities: `src/IMS.Core/Domain/Production/{BillOfMaterials,BomLine,ProductionOrder,ProductionOrderMaterial}.cs`
  - Services: `src/IMS.Service/Production/{Bom,ProductionOrder}Service.cs`
  - Web: `src/IMS.Web/Controllers/ProductionController.cs`, `src/IMS.Web/Views/Production/{Bom,BomForm,BomDetails,BomExplosion,OrderDetails}.cshtml`
- **Dependencies:** `StockService`, `Masters` (Items, Warehouses), `DocumentSequenceService`.

### 7. Sales (Order-to-Cash)
- **Purpose:** Manage Sales Orders (credit limit & FG shortfall checks, foreign currency, locked `OrderDate`, UoM auto-pricing), Deliveries (`CostAtSale` capture), 1-click Invoices, parent-invoice / child-payment partial installments (with note & optional `NextPaymentDate`), Customer Payments, and Customer Ledger.
- **Key files:**
  - Entities: `src/IMS.Core/Domain/Sales/{SalesOrder,SalesOrderLine,Delivery,DeliveryLine,Invoice,InvoiceLine,CustomerPayment,CustomerPaymentAllocation}.cs`
  - Services: `src/IMS.Service/Sales/{SalesOrder,Delivery,Invoice,CustomerPayment}Service.cs`
  - Web: `src/IMS.Web/Controllers/SalesController.cs`, `src/IMS.Web/Views/Sales/{OrderForm,InvoiceDetails,PaymentCreate,PaymentDetails}.cshtml`
- **Dependencies:** `StockService`, `Masters` (Customers, Items, Warehouses), `Production` (shortfall produce shortcut), `DocumentSequenceService`.

### 8. Dashboard & Reports
- **Purpose:** Interactive async-loading dashboard KPIs/charts and (planned) operational/financial reports.
- **Key files:**
  - Services: `src/IMS.Service/Dashboard/DashboardService.cs`
  - Web: `src/IMS.Web/Controllers/DashboardController.cs`, `ReportsController.cs` (placeholder)
- **Dependencies:** `PermissionService`, `IWorkContext`, `AppDbContext` read queries.

---

## Conventions and Rules

- **Build settings:** `Directory.Build.props` sets `net8.0`, `Nullable=enable`, `ImplicitUsings=enable`, `AnalysisLevel=latest`, `TreatWarningsAsErrors=false`.
- **EF Core mappings:** Plain entity classes in `IMS.Core` without data-annotation EF attributes; all table/column/relationship configs live in `IEntityTypeConfiguration<T>` classes under `src/IMS.Service/Data/Configurations/`.
- **Service boundaries:** Services return DTO records; Razor views do not receive EF entities directly.
- **Precision:** Quantities `decimal(18,4)`, unit costs/rates `decimal(18,4)`, money totals `decimal(18,2)`.
- **Security:** Global `AutoValidateAntiforgeryTokenAttribute`, HTTP-only `SameSite=Lax` auth cookies (8h sliding), Data Protection keys persisted to `App_Data/keys`.
- **Tests:** Integration tests run against a dedicated local PostgreSQL database (`IMSDB_Tests`, overridable via `IMS_TEST_CONNECTION`) that is dropped and recreated per run; `IMSDB` is never touched by tests.

---

## Change Log

- **2026-12-19:** Simplified `ProductionOrderStatus` from 5 states to 3 (`Planned` → `InProgress` → `Completed`, removing `Released` and `Cancelled`). Added `StartAsync` in `ProductionOrderService.cs` that validates full BOM raw material availability in the source warehouse before moving `Planned → InProgress`, replaced `OrderRelease`/`OrderCancel` with `OrderStart` in `ProductionController.cs`, added a 3-step progress bar + **Start Production (In Progress)** button in `OrderDetails.cshtml`, updated `BomService.cs`, `DashboardService.cs`, `site.js`, and `ProductionTests.cs` (134/134 tests passing).
- **2026-12-19:** Fixed right-corner button alignment across `Bom.cshtml`, `BomDetails.cshtml`, `BomForm.cshtml`, and `BomExplosion.cshtml` by removing AdminLTE's trailing `::after` clearfix pseudo-element on flex `.card-header`/`.card-body`/`.card-footer` containers (`.ims-no-clearfix` and `.ims-bom-hero > .card-body::after` in `site.css`, plus `ms-auto` on button groups).
- **2026-12-19:** Redesigned BOM & BOM Explosion views (`Bom.cshtml`, `BomDetails.cshtml`, `BomForm.cshtml`, `BomExplosion.cshtml`, `site.css`) with KPI cards, visual component tree connectors, stock coverage progress bars, preset qty buttons, and live effective qty calculation; filtered `/Production/BomCreate` dropdown (plus server-side check) to exclude products that already have a BOM, and `/Production/BomExplosion` to show only products with active BOMs (`BomService.cs`, `ProductionController.cs`, `ProductionViewModels.cs`, `ProductionTests.cs`).
- **2026-12-19:** Added parent-invoice / child-payment partial installment workflow for Sales (`CustomerPayment.NextPaymentDate` + migration `20261218190927_AddCustomerPaymentNextPaymentDate`, `CustomerPaymentService` validation & details, `InvoiceService` installment history & latest `NextPaymentDate`, inline partial/full payment form + note + history table on `InvoiceDetails.cshtml`, `PaymentCreate.cshtml` & `PaymentDetails.cshtml` updates, `SalesController.InvoiceAddPayment` / `InvoiceCancelPayment`, `MenuService` active prefix, and `CustomerPaymentTests`). Tests: 133/133 passing.
- **2026-12-18:** Assigned dedicated Bootstrap Icons to every child item in `MenuService.cs` matching each view instead of generic `bi-circle`.
- **2026-12-18:** Added hamburger toggle button inside the sidebar header (`_Layout.cshtml`, `site.css`, `site.js`), enabled AdminLTE `sidebar-mini sidebar-without-hover` click collapse with a 2-second delayed hover-open (`ims-sidebar-hover-open`) when collapsed, added icon tooltips in `Sidebar/Default.cshtml`, and persisted desktop collapse state in `localStorage`.
- **2026-12-18:** Locked `OrderDate` on Sales Orders and Purchase Orders (`OrderForm.cshtml` `readonly`, `SalesController` and `PurchaseController` enforce `DateTime.Today` on create and preserve original `OrderDate` on edit).
- **2026-12-17:** Updated Sales Order line form (`src/IMS.Web/Views/Sales/OrderForm.cshtml`) so `UnitPrice` (or `UnitPricePkr` in international currency mode) automatically recalculates from `item.salePrice * uom.factorToBase` whenever the selected item or UoM changes, and immediately triggers `recalc()`.
- **2026-12-17:** Created `docs/PROJECT-DETAIL.md` and `docs/STACK.md` from verified codebase, configs, migrations, and test results (`dotnet build` 0 warnings/0 errors; `dotnet test` 132/132 passing). Affected files: `docs/PROJECT-DETAIL.md`, `docs/STACK.md`.
- **Prior (recent git history on `main`):**
  - `28df68e`: Added dynamic, interactive dashboard with async widgets (`DashboardController`, `DashboardService`, `DashboardTests`).
  - `de295ab`: Added Finished and Raw Materials separation.
  - `3c25352`: Added foreign currency support to sales orders (`AddSalesOrderLineForeignAmounts` migration).
  - `822621f`: Improved inventory search, UI, and transfer workflows.
  - `ff97dde` / `6b12b59`: Refactored `PurchaseController`, enhanced menu activation, added `PurchaseOrderPayment` (`AddPurchaseOrderPayments` migration).
  - `c349608` / `52df66d` / `e36625c`: Standardized numeric formatting, refactored PO workflow, added dark mode, dual currency and GRN expense management.
  - `625ad55` / `376080a` / `e8669c3`: Added BOM & Production Order modules, Sales module (Orders, Deliveries, Invoices, Payments), and Supplier Payments & Ledger.
