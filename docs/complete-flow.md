# Button Company IMS — Complete Application Flow & Current Progress

> **Source Plan:** [Claude_Plan.md](../Claude_Plan.md) | **Tech Stack:** .NET 8 (ASP.NET Core MVC), EF Core 8 + PostgreSQL, AdminLTE 4, xUnit

---

## Section 1: Complete Application Flow (Start to End)

Yeh poora system ek **Button Manufacturing & Inventory Company** ka end-to-end operational flow cover karta hai — jahan raw materials khariday jate hain, warehouses mein track hote hain, BOM ke mutabiq buttons manufacture hote hain, aur finished goods customers ko deliver aur invoice kiye jate hain.

### High-Level Business Flow

```mermaid
flowchart LR
    A[Auth & Setup] --> B[Master Data & Opening Stock]
    B --> C[Purchase: PO -> GRN -> Stock IN -> Supplier Payment]
    C --> D[Warehouse Inventory: Ledger, Adjustments, Transfers]
    D --> E[Production: BOM -> Prod Order -> Issue Material -> Output IN]
    E --> F[Sales: SO -> Delivery OUT -> Invoice -> Customer Payment]
    F --> G[Dashboard, 11 Core Reports & Audit Log]
```

---

### Step-by-Step End-to-End Flow

#### 1. Authentication, Security & Administration
1. **Login (`/Account/Login`):** User email/username aur password se sign in karta hai (ASP.NET Core Identity cookie auth, 5 failed attempts par 15-minute lockout, har attempt `LoginHistory` mein record hota hai).
2. **First-Login Password Change (`/Account/ChangePassword`):** Seeded admin ya reset password wale user ko pehle login par password change karna lazmi hota hai (`MustChangePasswordFilter`).
3. **RBAC (Roles & Permissions):**
   - 8 seeded roles: `Admin`, `Manager`, `Purchase Officer`, `Sales Officer`, `Store Keeper`, `Production Supervisor`, `Accountant`, `Viewer`.
   - Har controller action `[HasPermission(...)]` se server-side protected hai aur sidebar menu user ki permissions ke mutabiq filter hota hai.
4. **Automatic Audit Trail:** `AppDbContext.SaveChanges` / `SaveChangesAsync` har `Added`, `Modified`, aur `Deleted` entity ka old/new JSON snapshot `AuditLogs` table mein save karta hai.

#### 2. Master Data & Opening Stock Setup
1. **Units of Measure (`/Masters/Uoms`):** Base aur transaction units (e.g., `Pcs`, `Dozen`, `Gross`, `Kg`, `Gram`, `Carton`, `Box`, `Roll`, `Meter`).
2. **Item Categories (`/Masters/Categories`):** Hierarchical categories (`Buttons` → `Plastic Buttons`, `Raw Material` → `Resin & Chemicals`, `Packaging`).
3. **Warehouses (`/Masters/Warehouses`):** `RawMaterialStore`, `WIP`, `FinishedGoods`, `Scrap`.
4. **Items & Per-Item UoM Conversions (`/Masters/Items`):**
   - Har item ka ek `BaseUom` hota hai (stock aur costing hamesha base unit mein hoti hai) aur per-item conversion factors (`Pcs = 1`, `Dozen = 12`, `Gross = 144`).
5. **Suppliers & Customers (`/Masters/Suppliers`, `/Masters/Customers`):** Payment terms, opening balance, aur customer credit limit.
6. **Excel Import (`/Masters/Import`):** ClosedXML se Items, Suppliers, aur Customers bulk import.
7. **Opening Stock (`/Inventory/OpeningStock`):** Initial warehouse-wise quantity aur unit cost entry (`OpeningStock` movement).

#### 3. Warehouse Inventory & Stock Ledger (Single Source of Truth)
- **Rule:** Koi bhi module `StockBalances` ko direct update nahi karta. Har stock movement `StockService.PostAsync()` se guzarta hai:
  - **Append-only `StockMovements` ledger** (kabhi update/delete nahi hota; corrections reverse movements se hoti hain).
  - **Weighted Average Cost (WAC):**
    - Stock **IN** par: `NewAvgCost = ((OldQty × OldAvgCost) + (InQty × InUnitCost)) / (OldQty + InQty)` (agar `OldQty <= 0` to `NewAvgCost = InUnitCost`).
    - Stock **OUT** par: current `AvgCost` use hota hai (average change nahi hota).
  - **Negative Stock Protection:** `Inventory.AllowNegativeStock` setting ke mutabiq block ya allow hota hai.
  - **Optimistic Concurrency:** `StockBalance.Version` token ek hi stock par concurrent deductions ko rokta hai.
- **Inventory Operations:**
  - **Stock Adjustment (`/Inventory/Adjustments`):** Physical count differences (`AdjustmentIn` / `AdjustmentOut`), reason aur manager approval threshold check ke saath.
  - **Stock Transfer (`/Inventory/Transfers`):** Ek transaction mein source warehouse se `TransferOut` aur destination mein `TransferIn` (same `AvgCost` par).
  - **Core Stock Views:** Stock on Hand, Stock Ledger (running balance), aur Low Stock alert (`QtyOnHand <= ReorderLevel`).

#### 4. Purchase Cycle (Procure-to-Pay)
```text
Purchase Order (Draft)
  ──[Approve]──▶ Approved
  ──[GRN (partial rows/qty)]──▶ Partially received
  ──[GRN (remaining rows/qty)]──▶ Received
  ──[Close]──▶ Closed
  (Draft/Approved without GRN ──[Cancel]──▶ Cancelled)
```
1. **Purchase Order (`/Purchase/Orders`):** Multi-line PO (item, UoM, qty, price, tax %). Server-side `QtyBase` conversion aur totals calculation + supplier last purchase rate suggestion + printable PO sheet (`/Purchase/OrderPrint/{id}`).
2. **Goods Receipt Note / GRN (`/Purchase/OrderReceive/{id}`, `/Purchase/Receipts`):**
   - PO ki poori ya partial lines receive ki ja sakti hain (e.g., 4 mein se 2 rows receive, 2 pending).
   - Over-receipt tolerance (`Purchase.OverReceiptTolerancePercent`, default 5%) validate hoti hai.
   - Freight / `OtherCharges` line values ke hisaab se `LandedUnitCost` mein distribute hota hai.
   - Posting par `StockService` se `PurchaseReceipt (+)` stock IN hota hai aur PO status `PartiallyReceived` / `Received` update hota hai.
   - Cancel karne par `PurchaseReturn (-)` stock reverse hota hai aur PO pending qty wapas barh jati hai (agar payment allocate na hui ho).
3. **Supplier Payments & Ledger (`/Purchase/Payments`, `/Purchase/SupplierLedger`):** Payment ko posted GRNs par allocate karna (atomic overpayment check) aur supplier-wise ledger (`Opening + GRNs − Payments`).

#### 5. Production Cycle (Recipe-to-Finished Goods)
```text
Bill of Materials (v1, v2...) ──▶ Production Order (Planned)
  ──[Release]──▶ Released
  ──[Issue Material]──▶ InProgress (Raw Material OUT)
  ──[Return Unused Material]──▶ InProgress (Raw Material IN)
  ──[Complete (Good + Scrap + Labor + Overhead)]──▶ Completed (Finished Goods IN @ UnitCost)
```
1. **Bill of Materials (`/Production/Bom`):**
   - Batch recipe (`OutputQtyBase`, e.g., 1000 Pcs) + components (`QtyBase`, `ScrapPercent`).
   - Ek finished item ka ek waqt mein ek hi `Active` BOM hota hai. Used BOM edit nahi hota (`New Version` se v+1 banta hai).
   - **Multi-level BOM Explosion (`/Production/BomExplosion`):** Semi-finished sub-assemblies ke saath recursive tree, cycle detection (`A → B → A` block), aur raw material stock vs shortage calculation.
2. **Production Order (`/Production/Orders`):**
   - Active BOM se `ProductionOrderMaterials` (`RequiredQtyBase` incl. scrap %) snapshot hota hai.
   - Source warehouse mein raw material shortage ho to alert + PO shortcut milta hai.
   - **Material Issue / Return:** `ProductionConsume (-)` aur `ProductionReturn (+)` movements via `StockService`. Required se >110% issue karne par remarks/reason lazmi hai.
   - **Complete:** `GoodQty`, `ScrapQty`, `LaborCost`, `OverheadCost` enter hote hain. `UnitCost = (MaterialCost + LaborCost + OverheadCost) / GoodQty` (scrap cost good units par absorb hoti hai) aur `ProductionOutput (+)` finished warehouse mein post hota hai.

#### 6. Sales Cycle (Order-to-Cash)
```text
Sales Order (Draft)
  ──[Confirm (Credit Limit + Stock Shortfall check)]──▶ Confirmed
  ──[Delivery (partial/full)]──▶ Partially delivered / Delivered (FG Stock OUT @ CostAtSale)
  ──[1-Click Invoice]──▶ Invoiced
  ──[Customer Payment]──▶ Paid
```
1. **Sales Order (`/Sales/Orders`):** Multi-line SO (UoM conversion, discount %, tax %).
   - **Confirm par:** Customer active check + Credit Limit check (`Outstanding + SO Total <= CreditLimit`).
   - **Availability & Shortfall:** Finished goods stock minus other open SOs dikhta hai; shortfall par direct **Produce** shortcut button milta hai jo Production Order form pre-fill karta hai.
2. **Delivery (`/Sales/OrderDeliver/{id}`, `/Sales/Deliveries`):** Partial ya full delivery, `SaleIssue (-)` via `StockService`, aur `CostAtSale` capture hota hai. Cancel karne par `SaleReturn (+)` reverse hota hai.
3. **Invoice (`/Sales/Invoices`):** Delivery se 1-click invoice (`DueDate = InvoiceDate + PaymentTermsDays`), `CostAtSale` copy hota hai profit calculation ke liye.
4. **Customer Payments & Ledger (`/Sales/Payments`, `/Sales/CustomerLedger`):** Invoices par payment allocation (Unpaid → Partial → Paid) aur customer-wise ledger (`Opening + Invoices − Payments`).

#### 7. Returns, Live Dashboard, Reports & Go-Live (End Phase)
1. **Purchase & Sales Returns:** Separate return documents (`PurchaseReturn` / `SalesReturn`) against GRN / Delivery.
2. **Live Dashboard (`/Dashboard`):** Real-time KPI cards + 6 Chart.js graphs (Monthly Sales vs Purchase, Top Items, Top Customers, Stock Value by Category, Production Output, Low Stock list) with `Reports.ViewCost` permission gating.
3. **11 Core Reports (`/Reports`) + Exports:** Stock Valuation, Dead/Slow Stock, Purchased vs Used vs Remaining, Pending PO/SO, Profit Margin, Production Variance/Yield, Customer/Supplier Aging (0–30, 31–60, 61–90, 90+ days), Excel (ClosedXML) & PDF (QuestPDF) exports.
4. **Admin Settings UI (`/Admin/Settings`):** System settings screen (`AllowNegativeStock`, tolerances, tax defaults, company info) + **Stock Consistency Check** tool (`SUM(StockMovements) == StockBalances`).
5. **Production Deployment & UAT:** Docker/IIS HTTPS deployment, automated DB backup + restore test, initial data migration, aur role-wise user training.

---

## Section 2: Jitna Work Abhi Tak Ho Gaya Hai (Current Status)

**Overall Progress:** `Claude_Plan.md` ke 18-day roadmap mein se **D1 se D12 tak ka core system complete hai (~70% overall)**, aur **90/90 automated tests** real PostgreSQL test database (`IMSDB_Tests`) par pass ho rahe hain.

### 1. Completed Modules (D1 – D12)

| Stage | Module | Implemented Files & Features |
|---|---|---|
| **D1–D2** | **Foundation, Auth, RBAC & Audit** | Layered architecture (`IMS.Core` → `IMS.Service` → `IMS.Web`), PostgreSQL + 10 EF Core migrations, Cookie Auth + Lockout + `MustChangePasswordFilter`, `[HasPermission]` + `PermissionTagHelper`, Users/Roles/LoginHistory/AuditLog admin screens, `DocumentSequenceService`, `SettingService`, `DataSeeder` + `DemoDataSeeder`. |
| **D3–D4** | **Master Data & Excel Import** | Full CRUD for Units of Measure, Item Categories, Warehouses, Items + per-item `ItemUoms` conversion grid, Suppliers, Customers, and ClosedXML bulk import (`/Masters/Import`). |
| **D5–D6** | **Warehouse Inventory Core** | `StockService` (append-only `StockMovements`, WAC costing, negative-stock protection, `StockBalance.Version` concurrency token), `OpeningStockService`, `StockAdjustmentService` (warehouse count sheet + threshold), `StockTransferService`, `InventoryReportService` (Stock on Hand, Stock Ledger with windowed running balance, Low Stock). |
| **D7–D8** | **Purchase Module** | `PurchaseOrderService` (create, edit draft, approve, close, cancel, last purchase price, printable PO `/Purchase/OrderPrint/{id}`), `GoodsReceiptService` (partial/full multi-line PO receiving, tolerance %, freight `OtherCharges` landed cost allocation, stock IN, GRN cancel reversal), `SupplierPaymentService` (atomic invoice/GRN allocation, cancel reversal, Supplier Ledger). |
| **D9–D10** | **Sales Module** | `SalesOrderService` (create, edit draft, confirm with credit-limit check, FG availability & shortfall view), `DeliveryService` (partial/full delivery, `SaleIssue` OUT, `CostAtSale`, cancel reversal), `InvoiceService` (1-click invoice from delivery, due date, cancel), `CustomerPaymentService` (atomic allocation, SO/Invoice status sync, Customer Ledger). |
| **D11–D12** | **Production Module** | `BomService` (batch BOMs, versioning, immutability once used, recursive multi-level `BomExplosion` with scrap % and cycle detection), `ProductionOrderService` (Planned → Released → Issue/Return material → Complete with scrap-absorbed `UnitCost`, yield %, material variance), full `/Production/Bom` & `/Production/Orders` UI, aur Sales Order shortfall se direct **Produce** shortcut button. |

### 2. Automated Test Coverage (90/90 Passing)

`tests/IMS.Tests/` mein **14 test suites (90 tests)** implemented aur passing hain:
- **Security & Seeders:** `DataSeederTests`, `DemoDataSeederTests`, `PermissionAuthorizationHandlerTests`, `PermissionPolicyProviderTests`, `PermissionServiceTests`
- **Masters:** `UomConversionTests`, `MasterImportTests`
- **Inventory:** `StockServiceTests` (WAC + concurrency), `OpeningStockServiceTests`, `InventoryDocumentTests`, `InventoryReportServiceTests`
- **Purchase:** `PurchaseOrderTests` (4-line partial/full receiving, tolerance, freight, close, cancel), `SupplierPaymentTests`
- **Production:** `ProductionTests` (multi-level BOM explosion with scrap %, cycle detection, versioning/locking, material issue/return, excess issue remarks check, completion unit cost & yield/variance)

---

### 3. Remaining Work (D13 – D18 & Minor Gaps)

| Item | Current State |
|---|---|
| **Sales Module Automated Tests** | Sales module (`SalesOrderService`, `DeliveryService`, `InvoiceService`, `CustomerPaymentService`) ka UI/backend complete hai, lekin `tests/IMS.Tests/` mein abhi Sales tests add hone baaqi hain. |
| **D13: Purchase & Sales Returns** | Separate `PurchaseReturn` / `SalesReturn` documents aur UI abhi nahi bane (internally `MovementType` cancel reversals mein use hota hai). |
| **D14: Live Dashboard** | `/Dashboard` abhi static placeholder KPI cards dikhata hai; live SQL queries aur 6 Chart.js graphs baaqi hain. |
| **D15: Core Reports, Print & Settings UI** | `/Reports`, `/Reports/Profit`, aur `/Admin/Settings` abhi placeholder pages hain; baaqi 8 core reports, Excel/PDF exports (ClosedXML / QuestPDF), aur SO/Invoice print views baaqi hain. |
| **D16–D18: Hardening & Go-Live** | Stock Consistency Check screen (`SUM(StockMovements) == StockBalances`), concurrency/E2E tests for Sales, Docker/IIS HTTPS deployment, automated backup + restore test, aur UAT. |
| **Minor Feature Gaps in D8–D9** | Direct GRN without PO (currently GRN is against approved/partial PO); Credit-limit override permission on Sales Order confirmation. |
