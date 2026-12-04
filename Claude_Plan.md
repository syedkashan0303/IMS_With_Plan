# Button Company Inventory System: Complete Plan (3 Weeks)

> **Version:** 1.0 | **Timeline:** 18 working days (3 hafte, Mon–Sat) | **Team:** 1 developer (2 hon to Section 17 dekho)

---

## 1. Project Ka Maqsad Aur Business Samajh

### 1.1 Business ki tasveer
Company buttons ki hai. Yeh raw material kharidti hai (resin, dye, dhaaga, packaging). Phir manufacture/assemble karke finished buttons banati hai aur customers ko bechti hai.

**Poora flow:**

```text
Supplier --PO--> GRN (stock IN) --> Raw Material Store
                                      |
                              Production Order (BOM ke mutabiq)
                              Material Issue (stock OUT) + Output (stock IN)
                                      |
                              Finished Goods Store
                                      |
Customer --SO--> Delivery (stock OUT) --> Invoice --> Payment
```

### 1.2 System ko kin sawalon ka jawab dena hai
1. Kitna stock available hai (item-wise, warehouse-wise)?
2. Kitna purchase hua, kitna production mein use hua, kitna bika, kitna zaya hua?
3. Stock ki value kitni hai, aur har item ka munafa kitna hai?
4. Kis supplier ko kitna dena hai, aur kis customer se kitna lena hai?
5. Kis ne kya change kiya (audit)?

### 1.3 Kamyabi ka maiyar (Definition of Success)
- Ek purchase ka poora chakkar chalna: PO → GRN → stock barhna → supplier payment.
- Ek production ka poora chakkar chalna: BOM → Production Order → material issue → output → cost per unit.
- Ek sale ka poora chakkar chalna: SO → Delivery → Invoice → Payment.
- Stock ledger ka total hamesha stock balance ke barabar ho.
- Roles ke hisaab se access ho, aur dashboard/reports sahi numbers dikhayen.

---

## 2. Scope: Kya Hoga Aur Kya Nahi (3 Hafte Ke Hisaab Se)

3 hafte bohat kam hain, is liye scope MoSCoW se bant diya hai.

| Priority | Feature |
|---|---|
| **MUST (Week 1–3 mein zaroor)** | Login/Roles/Permissions, Master Data (Items, UoM, Suppliers, Customers, Warehouses), Stock Ledger, Opening Stock, Adjustment, Transfer, PO, GRN, SO, Delivery, Invoice, Payments, BOM, Production Order (issue/output/scrap), Dashboard, 10 core reports, Audit log, Backup |
| **SHOULD (agar waqt bacha)** | Purchase/Sales Return, Excel import (items/opening stock), PDF export (PO/Invoice), Low-stock email |
| **COULD (Phase 2)** | Batch/Dye-lot tracking, Barcode/QR, Multi-currency, Approval levels, Purchase Request, Quotation |
| **WON'T (abhi nahi)** | Full accounting (GL/Journal), Payroll, Mobile app, Multi-company, Multi-branch, e-commerce integration |

**Zaroori farq:** Receivable/Payable sirf **sub-ledger level** par hoga (customer/supplier ka kitna baqaya hai). Is mein journal entries ya trial balance nahi hongi.

---

## 3. Technology Stack (3 Hafte Ke Liye Fast Choice)

| Layer | Choice | Wajah |
|---|---|---|
| Runtime | .NET 10 LTS (ya .NET 8 LTS) | Stable, support lamba |
| App type | **ASP.NET Core MVC (Razor Views)**, ek hi web project | Alag API + alag frontend banane mein 4–5 din zyada lagte; MVC mein UI aur backend ek jagah hota hai |
| Database | **PostgreSQL** (SQL Server bhi chalega) | Free, stable. EF Core se dono chalte hain |
| ORM | EF Core (CRUD) + raw SQL/Dapper (heavy reports) | Speed + control |
| Auth | ASP.NET Core Identity (**cookie auth**) | JWT ki zaroorat nahi, kyunke API alag nahi |
| Authorization | Permission-based policies (role claims) | Flexible |
| UI | Bootstrap 5 + AdminLTE/Tabler template | Template se UI ka bohat waqt bachta hai |
| Grids | DataTables (server-side paging) | Lists, search, sort |
| Dropdown search | Select2 | Item/customer search |
| Charts | Chart.js | Dashboard graphs |
| Excel | ClosedXML | Export/Import |
| PDF | QuestPDF (license terms check kar lo) | PO, Invoice print |
| Logging | Serilog (file sink) | Errors trace karna |
| Validation | DataAnnotations + service-level business checks | FluentValidation se waqt bachane ke liye bahar rakha |
| Tests | xUnit | Stock/Costing/BOM tests |
| Deploy | Docker Compose (app + postgres) ya IIS | Section 14 |

> Agar aap Blazor ya React mein comfortable ho to wo bhi ho sakta hai. Magar 3 hafte mein MVC sab se kam risk wala raasta hai.

---

## 4. Architecture Aur Solution Structure

**Modular Monolith**: ek application, andar alag modules. Microservices nahi.

```text
ButtonInventory.sln
├── src/
│   ├── ButtonInventory.Domain/           # Entities, Enums, BusinessException
│   │   ├── Common/      (BaseEntity, IAuditable, ISoftDelete)
│   │   ├── Masters/     (Item, Uom, Supplier, Customer, Warehouse)
│   │   ├── Inventory/   (StockMovement, StockBalance, Adjustment, Transfer)
│   │   ├── Purchasing/  (PO, GRN, SupplierPayment)
│   │   ├── Sales/       (SO, Delivery, Invoice, CustomerPayment)
│   │   └── Production/  (Bom, ProductionOrder, ...)
│   ├── ButtonInventory.Infrastructure/   # DbContext, Configurations, Migrations, Seed
│   │   └── Services/    (StockService, DocumentNumberService, PurchaseService,
│   │                     SalesService, ProductionService, ReportService, UomService)
│   └── ButtonInventory.Web/              # Controllers, Views, ViewModels, wwwroot
│       └── Areas or Controllers per module
└── tests/
    └── ButtonInventory.Tests/
```

**Architecture ke rules:**
1. Controller patla (thin) rakho. Business logic **Services** mein ho.
2. Stock mein koi bhi tabdeeli sirf `StockService` se ho. Koi aur code `StockBalance` ko direct na chhue.
3. Har posting (GRN, Delivery, Production wagaira) **ek database transaction** mein ho.
4. Confirmed/Posted document edit nahi hota. Sirf Cancel/Reverse hota hai.

---

## 5. Database Design

### 5.1 Common columns (har table mein)
`Id`, `CreatedAt`, `CreatedBy`, `UpdatedAt`, `UpdatedBy`, `IsDeleted` (soft delete), aur zaroorat par `Version` (int, concurrency token).

**Precision rules:** Quantity `decimal(18,4)`, Cost/Rate `decimal(18,4)`, Money total `decimal(18,2)`.

### 5.2 Master Tables

**Items**
| Column | Detail |
|---|---|
| Code, Name | Unique code, jaise `BTN-4H-24L-BLK` |
| ItemType | RawMaterial, SemiFinished, Finished, Packaging, Consumable |
| CategoryId | ItemCategories se |
| BaseUomId | Stock hamesha isi unit mein rakha jata hai (buttons: Pcs, resin: Kg) |
| PurchaseUomId, SalesUomId | Default units (jaise Gross) |
| Size (Ligne), Color, Material, Holes | Button ki attributes (Finished/Semi ke liye) |
| ReorderLevel, ReorderQty | Low stock alert |
| StandardCost, SalePrice | Reference values |
| IsActive | |

**UnitsOfMeasure:** Id, Name (Pcs, Dozen, Gross, Kg, Gram, Carton, Box, Roll, Meter).

**ItemUoms** (UoM conversion, har item ke liye alag): `ItemId, UomId, FactorToBase`
- Base UoM ka factor hamesha **1** hota hai.
- Misaal Item "Blank Button 24L": Pcs=1, Dozen=12, Gross=144, Carton=14400.
- Misaal "Resin": Kg=1, Gram=0.001, Bag(25kg)=25.

**ItemCategories:** Id, Name, ParentId.

**Warehouses:** Id, Name, Type (RawMaterialStore, WIP, FinishedGoods, Scrap).

**Suppliers / Customers:** Code, Name, Phone, Email, Address, TaxNo (NTN/GST), PaymentTermsDays, CreditLimit (sirf customer), OpeningBalance, IsActive.

### 5.3 Inventory Tables

**StockMovements** (ledger, **sirf INSERT**, kabhi update/delete nahi)
| Column | Detail |
|---|---|
| Id (long) | |
| MovementDate | Asal transaction ki date |
| ItemId, WarehouseId | |
| MovementType | Enum (neeche table) |
| QtyBase | Base UoM mein. IN = positive, OUT = negative |
| UnitCost | Per base unit cost |
| ReferenceType, ReferenceId, ReferenceNo | Kis document se bana ("GRN", 15, "GRN-2026-0015") |
| Remarks | |
| CreatedAt, CreatedBy | |

**StockBalances** (current stock ka summary, speed ke liye): `ItemId, WarehouseId, QtyOnHand, AvgCost, Version`. Isme `(ItemId, WarehouseId)` unique hai.

**StockAdjustments / Lines:** Header (No, Date, Reason, Status) aur Lines (ItemId, WarehouseId, SystemQty, CountedQty, DiffQty, UnitCost).

**StockTransfers / Lines:** From/To Warehouse, Items, Qty, Status.

### 5.4 Purchase Tables
- **PurchaseOrders:** PoNo, SupplierId, OrderDate, ExpectedDate, Status, SubTotal, TaxTotal, Total, Remarks, ApprovedBy, ApprovedAt.
- **PurchaseOrderLines:** PoId, ItemId, UomId, Qty, QtyBase, UnitPrice, TaxPercent, LineTotal, **ReceivedQtyBase**.
- **GoodsReceipts:** GrnNo, PoId (nullable), SupplierId, WarehouseId, ReceiptDate, SupplierInvoiceNo, OtherCharges (freight), Total, PaidAmount, Status (Draft/Posted/Cancelled).
- **GoodsReceiptLines:** GrnId, PoLineId, ItemId, UomId, Qty, QtyBase, UnitPrice, LandedUnitCost, LineTotal.
- **SupplierPayments:** PayNo, SupplierId, Date, Amount, Method (Cash/Bank/Cheque), RefNo; **SupplierPaymentAllocations:** PaymentId, GrnId, Amount.

### 5.5 Sales Tables
- **SalesOrders:** SoNo, CustomerId, OrderDate, DeliveryDate, Status, SubTotal, TaxTotal, Total.
- **SalesOrderLines:** SoId, ItemId, UomId, Qty, QtyBase, UnitPrice, DiscountPercent, TaxPercent, LineTotal, **DeliveredQtyBase**.
- **Deliveries:** DeliveryNo, SoId, CustomerId, WarehouseId, Date, Status, VehicleNo/Remarks.
- **DeliveryLines:** DeliveryId, SoLineId, ItemId, UomId, Qty, QtyBase, **CostAtSale** (avg cost us waqt).
- **Invoices:** InvoiceNo, DeliveryId, SoId, CustomerId, Date, DueDate, SubTotal, Tax, Total, PaidAmount, Status (Unpaid/Partial/Paid/Cancelled).
- **InvoiceLines:** InvoiceId, ItemId, Qty, UnitPrice, Tax, LineTotal, CostAtSale.
- **CustomerPayments / Allocations:** supplier payments jaisa hi.
- **(Should)** SalesReturns, PurchaseReturns (Header + Lines).

### 5.6 Production Tables
- **BillOfMaterials:** BomCode, FinishedItemId, **Version**, **OutputQtyBase** (BOM ek batch ka hai, jaise 1000 Pcs), IsActive, EffectiveFrom, Notes.
- **BomLines:** BomId, ComponentItemId, QtyBase (OutputQty ke liye), **ScrapPercent** (expected wastage %), Remarks.
- **ProductionOrders:** PoNo (ProdNo), FinishedItemId, BomId, PlannedQtyBase, Status, PlannedStart, PlannedEnd, SourceWarehouseId, OutputWarehouseId, **GoodQtyBase, ScrapQtyBase**, LaborCost, OverheadCost, MaterialCost, TotalCost, UnitCost, SalesOrderId (nullable).
- **ProductionOrderMaterials:** ProdId, ItemId, **RequiredQtyBase** (BOM se), **IssuedQtyBase**, **ReturnedQtyBase**, IssuedCost.
- **ProductionScrapLines (optional):** ProdId, ItemId, Qty, Reason.

### 5.7 Security/System Tables
Identity tables (Users, Roles, UserRoles, **RoleClaims = permissions**), `AuditLogs` (UserId, Action, EntityName, EntityId, OldValues JSON, NewValues JSON, Date, IP), `LoginHistory`, `Settings` (key/value), `DocumentSequences` (DocType, Year, LastNumber, Prefix).

### 5.8 Indexes (performance)
- `StockMovements(ItemId, WarehouseId, MovementDate)` aur `StockMovements(ReferenceType, ReferenceId)`
- `StockBalances(ItemId, WarehouseId)` UNIQUE
- Har document table par `(Status, Date)`, aur `SupplierId`/`CustomerId` par index.
- Items.Code UNIQUE (filtered: `IsDeleted = false`).

---

## 6. Core Logic 1: Stock Ledger Aur Stock Service

### 6.1 Asool
`Item.Quantity = 50` jaisa direct edit **kabhi nahi**. Har tabdeeli ek `StockMovement` banati hai, aur `StockBalance` usi transaction mein update hota hai. Is se poori history aur audit milti hai.

### 6.2 Movement Types
| Type | Sign | Kab |
|---|---|---|
| OpeningStock | + | Shuruaati stock |
| PurchaseReceipt | + | GRN post |
| PurchaseReturn | − | Supplier ko wapsi |
| SaleIssue | − | Delivery post |
| SaleReturn | + | Customer se wapsi |
| ProductionConsume | − | Raw material production ko gaya |
| ProductionReturn | + | Bacha hua material wapas store |
| ProductionOutput | + | Finished/semi goods bane |
| AdjustmentIn / AdjustmentOut | ± | Physical count ka farq |
| TransferOut / TransferIn | − / + | Warehouse transfer |
| Scrap | − | Zaya hua maal (store mein se) |

### 6.3 Weighted Average Cost (WAC)
Jab stock **IN** hota hai, naya average cost yeh banta hai:

$$\text{NewAvgCost} = \frac{(\text{OldQty} \times \text{OldAvgCost}) + (\text{InQty} \times \text{InUnitCost})}{\text{OldQty} + \text{InQty}}$$

Jab stock **OUT** hota hai, to cost = us waqt ka `AvgCost`. Average cost OUT par change nahi hota. Movement mein yahi cost save hoti hai, is se COGS aur munafa nikalta hai.

**Misaal:**
- Resin pehle 100 kg @ 200 = 20,000
- Naya GRN 100 kg @ 220 = 22,000
- NewAvg = (20,000 + 22,000) / 200 = **210/kg**
- Ab 50 kg production mein gaya to cost = 50 × 210 = 10,500, aur average 210 hi rehta hai.

### 6.4 StockService (code ka dhancha)

```csharp
public class StockPostingRequest
{
    public int ItemId { get; set; }
    public int WarehouseId { get; set; }
    public MovementType Type { get; set; }
    public decimal QtyBase { get; set; }       // IN = +, OUT = -
    public decimal UnitCost { get; set; }      // sirf IN ke liye zaroori
    public DateTime Date { get; set; }
    public string ReferenceType { get; set; } = "";
    public int ReferenceId { get; set; }
    public string ReferenceNo { get; set; } = "";
    public string? Remarks { get; set; }
}

public class StockService : IStockService
{
    private readonly AppDbContext _db;
    private readonly ISettingsService _settings;
    private readonly ICurrentUser _user;

    public async Task<decimal> PostAsync(StockPostingRequest r)
    {
        if (r.QtyBase == 0) throw new BusinessException("Quantity zero nahi ho sakti.");

        var bal = await _db.StockBalances
            .FirstOrDefaultAsync(b => b.ItemId == r.ItemId && b.WarehouseId == r.WarehouseId);

        if (bal == null)
        {
            bal = new StockBalance { ItemId = r.ItemId, WarehouseId = r.WarehouseId };
            _db.StockBalances.Add(bal);
        }

        decimal costUsed;
        if (r.QtyBase > 0)   // ---- IN ----
        {
            costUsed = r.UnitCost;
            var newQty = bal.QtyOnHand + r.QtyBase;
            bal.AvgCost = (bal.QtyOnHand <= 0)
                ? r.UnitCost
                : ((bal.QtyOnHand * bal.AvgCost) + (r.QtyBase * r.UnitCost)) / newQty;
            bal.QtyOnHand = newQty;
        }
        else                 // ---- OUT ----
        {
            if (!await _settings.AllowNegativeStockAsync() && bal.QtyOnHand + r.QtyBase < 0)
                throw new BusinessException(
                    $"Stock kam hai. Maujood: {bal.QtyOnHand}, Darkar: {-r.QtyBase}");
            costUsed = bal.AvgCost;
            bal.QtyOnHand += r.QtyBase;
        }

        bal.Version++;   // [ConcurrencyCheck]: do users ek saath nikalen to ek ko error aaye

        _db.StockMovements.Add(new StockMovement
        {
            MovementDate = r.Date, ItemId = r.ItemId, WarehouseId = r.WarehouseId,
            MovementType = r.Type, QtyBase = r.QtyBase, UnitCost = costUsed,
            ReferenceType = r.ReferenceType, ReferenceId = r.ReferenceId,
            ReferenceNo = r.ReferenceNo, Remarks = r.Remarks,
            CreatedAt = DateTime.UtcNow, CreatedBy = _user.UserName
        });

        return costUsed;   // caller isay COGS/production cost mein use karta hai
    }
}
```

**Caller ka pattern (har posting service mein):**

```csharp
await using var tx = await _db.Database.BeginTransactionAsync();
try
{
    // 1. document load + validate (status, qty, permissions)
    // 2. har line ke liye _stock.PostAsync(...)
    // 3. document status update, PO/SO progress update
    await _db.SaveChangesAsync();
    await tx.CommitAsync();
}
catch (DbUpdateConcurrencyException)
{
    await tx.RollbackAsync();
    throw new BusinessException("Kisi aur user ne isi stock ko change kiya. Dobara koshish karo.");
}
catch { await tx.RollbackAsync(); throw; }
```

### 6.5 Reversal (Cancel) ka logic
Posted document cancel karna ho to purane movement delete nahi hote. Naye **ulte movements** bante hain (GRN cancel = same qty ka −). GRN cancel tabhi ho sakta hai jab stock kaafi ho, warna error aata hai. Cancel ke baad PO line ka `ReceivedQtyBase` bhi kam hota hai.

### 6.6 Consistency check (Admin tool)
Ek screen/job jo `SUM(StockMovements.QtyBase)` ko `StockBalances.QtyOnHand` se compare kare. Farq mile to alert aaye. Is se pata chalta hai ke koi code ne rule toda hai.

---

## 7. Core Logic 2: UoM Conversion

**Rule:** Stock aur costing hamesha **base UoM** mein hoti hai. User jis unit mein likhe (Gross, Dozen), document line use base mein convert karke `QtyBase` mein save karti hai.

$$\text{QtyBase} = \text{Qty} \times \text{FactorToBase}(\text{Item}, \text{UoM})$$

$$\text{UnitCostBase} = \frac{\text{UnitPrice (document UoM)}}{\text{FactorToBase}}$$

**Misaal:** 10 Gross buttons @ Rs. 360/Gross
- QtyBase = 10 × 144 = **1,440 Pcs**
- UnitCostBase = 360 / 144 = **Rs. 2.5/Pcs**

**Implementation:** `IUomService.ToBase(itemId, uomId, qty)`. Agar item ke `ItemUoms` mein wo UoM nahi hai to error aaye. Document line save/post dono jagah yeh service use hoti hai. UI par line mein Base Qty (read-only) dikhao taake user ko confirm ho.

---

## 8. Modules Ka Detailed Logic

### 8.1 Auth, Users, Roles, Permissions
- Login (Identity cookie), lockout 5 galat attempts par, password policy.
- Admin user management: create/disable user, role assign, password reset.
- **Permissions** ek constants class mein hon (`Permissions.Purchase_Approve = "Purchase.Approve"`), aur role claims ki shakal mein save hon.
- Controller par `[Authorize(Policy = "Purchase.Approve")]` ya custom `[HasPermission(...)]` attribute lagao.
- View mein bhi button tabhi dikhao jab permission ho (`@if (await Auth.CanAsync("Purchase.Approve"))`).
- Login history save karo (user, time, IP, success/fail).

**Permission list (core):**
`Masters.View/Manage`, `Purchase.View/Create/Approve/Receive/Cancel`, `Sales.View/Create/Confirm/Deliver/Invoice/Cancel`, `Inventory.View/Adjust/Transfer`, `Production.View/Manage/Issue/Complete`, `Payments.Manage`, `Reports.View`, `Reports.ViewCost` (cost/profit), `Users.Manage`, `Settings.Manage`, `Audit.View`.

**Role Matrix:**
| Role | Permissions |
|---|---|
| Admin/Owner | Sab kuch |
| Manager | Approve, saari View, Reports.ViewCost |
| Purchase Officer | Masters.View, Purchase.* (Approve ke siwa), Suppliers |
| Sales Officer | Masters.View, Sales.* (Cancel ke siwa), Customers |
| Store Keeper | Purchase.Receive, Sales.Deliver, Inventory.* |
| Production Supervisor | Production.*, BOM view, Inventory.View |
| Accountant | Payments.Manage, Reports.View + ViewCost, ledgers |
| Viewer | Sirf Reports.View (cost nahi) |

### 8.2 Master Data
**Items:** Create/edit/deactivate. Code unique ho. Item par transaction ho jaye to `BaseUomId` badalna band hona chahiye (warna purani qty ke maane badal jate hain). `ItemUoms` ko item form mein grid ki shakal mein rakho.

**Suppliers/Customers:** CRUD, opening balance, credit limit (customer), payment terms. Customer ko disable karo to naye SO na ban saken.

**Warehouses:** 3 default (Raw Material Store, WIP, Finished Goods) seed hon.

**Validation:** Duplicate code, negative reorder level, base UoM ka factor 1 hona (system khud enforce kare).

### 8.3 Inventory
**Opening Stock:** Ek baar ki screen/Excel import. Har item ke liye qty aur cost lo, phir `OpeningStock` movement banao. Is ke baad yeh screen lock ho jaye (ya sirf Admin ke liye khuli rahe).

**Stock Adjustment (physical count):**
1. Store keeper warehouse chun kar count sheet banata hai (system qty dikhti hai).
2. Counted qty likhta hai, aur `Diff = Counted − System` nikalta hai.
3. Post karne par: Diff positive ho to `AdjustmentIn` (cost = current avg), negative ho to `AdjustmentOut`.
4. Reason zaroori hai (Damage/Count Error/Theft/Other), aur audit log mein jata hai.
5. Bari value ka adjustment ho to Manager approval chahiye (setting).

**Stock Transfer:** `TransferOut` (from) aur `TransferIn` (to), dono **ek transaction** mein, aur **same cost** par. Status: Draft → Posted.

**Low stock:** `QtyOnHand (sab warehouses ka total) <= ReorderLevel`. Dashboard par dikhao.

### 8.4 Purchase Module

**PO status flow:**

```text
Draft → Approved → PartiallyReceived → Received → Closed
   ↘ Cancelled (sirf Draft/Approved, jab koi GRN na ho)
```

**PO logic:**
- Lines mein item, UoM, qty, price, tax. Totals server par dobara calculate hon. Client ke bheje totals par bharosa na karo.
- Approve karne par edit lock ho jata hai. Approval ke liye `Purchase.Approve` permission chahiye, aur approver aur creator alag hon (setting).
- Supplier ki previous price suggestion dikhao (last purchase rate).

**GRN logic (stock IN):**
1. GRN PO se banta hai (pending qty auto-fill ho) ya bina PO ke direct banta hai.
2. **Validation:** `GRN Qty <= PO Pending Qty × (1 + tolerance%)`. Tolerance default 5% (setting).
3. **Landed cost (freight):** `OtherCharges` ko lines ki value ke hisaab se taqseem karo:

$$\text{LandedUnitCost} = \text{UnitCostBase} + \frac{\text{OtherCharges} \times \frac{\text{LineValue}}{\text{TotalValue}}}{\text{QtyBase}}$$

4. Post par: har line ke liye `StockService.PostAsync(PurchaseReceipt, +QtyBase, LandedUnitCost)`.
5. PO line ka `ReceivedQtyBase` barhao. Saari lines poori hon to PO = Received, warna PartiallyReceived.
6. Supplier ka payable barhta hai (GRN Total).
7. **GRN hi purchase bill hai** (MVP mein alag Supplier Invoice nahi). `SupplierInvoiceNo` sirf reference ke liye hai.

**Supplier Payment:** Payment banao, GRNs par allocate karo. `Payment <= Outstanding`. `GRN.PaidAmount` update ho. Supplier ledger: Opening + GRNs − Payments − Returns.

**(Should) Purchase Return:** GRN ke against. Stock `PurchaseReturn (−)` aur payable kam. Qty `<= Received − AlreadyReturned`.

### 8.5 Sales Module

**SO status flow:**

```text
Draft → Confirmed → PartiallyDelivered → Delivered → Invoiced → Paid
   ↘ Cancelled (jab tak delivery na hui ho)
```

**SO Confirm par checks:**
1. **Credit limit:** `Customer Outstanding + SO Total > CreditLimit` ho to warn/block (override ke liye alag permission).
2. **Stock availability:** har line ke liye `Available (FG warehouse) − OtherOpenSOQty` dikhao. Kam ho to **Shortfall** dikhao aur button do "Production Order banao" (shortfall qty ke saath pre-filled).

**Delivery (stock OUT):**
1. SO ke pending lines se banti hai. `DeliveryQty <= SO Pending Qty`.
2. Post par: `SaleIssue (−)`. Is se `costUsed` milti hai, wo `DeliveryLine.CostAtSale` mein save ho.
3. Stock kam ho to post na ho (jab tak negative stock allowed na ho).
4. SO line ka `DeliveredQtyBase` barhta hai, aur status update hota hai.

**Invoice:**
- Delivery se **ek click mein** banta hai (qty = delivered qty, price = SO price).
- `DueDate = InvoiceDate + Customer.PaymentTermsDays`.
- Tax (GST/Sales Tax) har line par % se. Total server par calculate hota hai.
- `CostAtSale` lines mein copy hoti hai, is se profit report banti hai.

**Customer Payment:** Invoices par allocate hoti hai. Invoice status Unpaid/Partial/Paid. Customer ledger: Opening + Invoices − Payments − Returns.

**(Should) Sales Return:** Stock `SaleReturn (+)` original `CostAtSale` par, aur receivable kam.

### 8.6 Production Module (Business ka Dil)

**BOM ki misal (1000 Pcs 24L Black 4-Hole button ka ek batch):**

| Component | Qty | Unit | Scrap % |
|---|---|---|---|
| Resin | 12 | Kg | 3% |
| Black Dye | 0.5 | Kg | 2% |
| Polybag | 10 | Pcs | 0% |

**BOM versioning:**
- BOM ke `Version` hote hain (v1, v2...). Ek item ka ek waqt mein ek hi **Active** BOM ho.
- Agar BOM kisi Production Order mein use ho chuka ho to usay edit nahi kar sakte. "New Version banao" ka button purani BOM copy karke v+1 banata hai. Is tarah purani production history purani recipe par hi rehti hai.

**Multi-level BOM:** Semi-finished item (jaise Blank Button) ki apni BOM hoti hai. Har level ka **alag Production Order** banta hai. "BOM Explosion" screen recursive hoti hai aur sab levels ka requirement aur shortage dikhati hai:

```csharp
// Pseudo-code
List<Requirement> Explode(int itemId, decimal qtyNeeded, int level = 0)
{
    var bom = GetActiveBom(itemId);
    if (bom == null) return new() { new Requirement(itemId, qtyNeeded, level) }; // raw material
    var list = new List<Requirement>();
    foreach (var line in bom.Lines)
    {
        var need = line.QtyBase * (qtyNeeded / bom.OutputQtyBase) * (1 + line.ScrapPercent / 100m);
        list.AddRange(Explode(line.ComponentItemId, need, level + 1));
    }
    return list;
}
```

Cycle detection zaroor rakho (A → B → A), warna infinite loop banega.

**Production Order status flow:**

```text
Planned → Released → InProgress → Completed
   ↘ Cancelled (jab tak material issue na hua ho)
```

**Step 1, Create (Planned):**
- Finished item aur planned qty chuno. System active BOM utha kar requirement calculate karta hai:

$$\text{Required}_i = \text{BomQty}_i \times \frac{\text{PlannedQty}}{\text{BomOutputQty}} \times \left(1 + \frac{\text{Scrap\%}_i}{100}\right)$$

- Requirement `ProductionOrderMaterials` mein save hoti hai, taake BOM baad mein badle to bhi order purani requirement par rahe.
- Availability check dikhao (kya raw material kaafi hai?). Kam ho to **Purchase Suggestion** dikhao (shortage qty).

**Step 2, Release:** Manager/Supervisor confirm karta hai. Abhi stock ko haath nahi lagta.

**Step 3, Material Issue (InProgress):**
- Store keeper/supervisor material issue karta hai. Default qty = Required, aur partial/extra issue bhi ho sakta hai.
- Har issue par `ProductionConsume (−)` movement banta hai, `IssuedQtyBase` barhta hai, aur `IssuedCost += qty × avgCost`.
- Zyada issue ho (Issued > Required × 1.1) to reason maanga jaye. Yehi cheez wastage/variance report mein aati hai.
- Bacha hua material wapas aaye to `ProductionReturn (+)`.

**Step 4, Complete:**
1. User **GoodQty** aur **ScrapQty** daalta hai (aur chahe to LaborCost, OverheadCost).
2. `MaterialCost = Σ IssuedCost − Σ ReturnedCost`
3. `TotalCost = MaterialCost + LaborCost + OverheadCost`

$$\text{UnitCost} = \frac{\text{TotalCost}}{\text{GoodQty}}$$

4. `ProductionOutput (+GoodQty)` movement `UnitCost` par banta hai. WAC khud update ho jata hai.
5. **Scrap ki cost good units par aati hai.** Scrap zyada hoga to unit cost badhegi, aur yehi asli nuqsan hai jo report mein dikhta hai.
6. Status Completed hota hai. Uske baad edit nahi hota.

**Variance (standard vs actual):**
- `Standard = Required (BOM se)`, `Actual = Issued − Returned`
- `Variance = Actual − Standard`, aur `Variance% = Variance / Standard × 100`.
- **Yield %** = `GoodQty / (GoodQty + ScrapQty) × 100`.

### 8.7 Document Numbering
`DocumentSequences` table: `(DocType, Year) → LastNumber`. Format: `PO-2026-0001`, `GRN-2026-0001`, `SO-`, `DEL-`, `INV-`, `PRD-`, `ADJ-`, `TRF-`, `PAY-`.
- Number **post/save ke waqt** transaction ke andar generate ho, aur row lock ya concurrency retry se duplicate na ban sake.
- Saal badalne par sequence 1 se shuru ho.

### 8.8 Audit Log
- `DbContext.SaveChangesAsync` override karo. `ChangeTracker` se Added/Modified/Deleted entries nikalo aur `AuditLogs` mein likho (user, entity, id, old/new JSON, time).
- Stock-related aur approval actions ko khaas tor par log karo.
- Audit log ko read-only rakho, sirf Admin dekh sake.

### 8.9 Soft Delete
Masters aur documents mein `IsDeleted`. EF Core **Global Query Filter** (`HasQueryFilter(x => !x.IsDeleted)`) lagao. Transaction wali cheez (item jis ka movement hai, customer jis ka invoice hai) ko delete ke bajaye **Deactivate** karo.

### 8.10 Settings
`AllowNegativeStock` (default false), `CostingMethod` (WAC), `OverReceiptTolerancePercent` (5), `DefaultTaxPercent`, `CompanyName/Logo/Address` (print ke liye), `AdjustmentApprovalThreshold`, `LowStockEmail`.

---

## 9. Reports Aur Dashboard

### 9.1 Dashboard (Chart.js)
| Widget | Logic |
|---|---|
| KPI cards | Aaj/Mahine ki sales, purchases, stock value, low-stock count, pending PO/SO, receivable, payable |
| Monthly Sales vs Purchase (bar) | Pichle 12 mahine, `SUM(Invoice.Total)` aur `SUM(GRN.Total)` month-wise |
| Top 10 Items (bar) | Mahine/saal mein `SUM(InvoiceLines.Qty)` |
| Top 5 Customers | `SUM(Invoice.Total)` by customer |
| Stock Value by Category (pie) | `SUM(QtyOnHand × AvgCost)` by category |
| Production Output (line) | Mahine-wise `GoodQty`, aur scrap % |
| Low Stock list | Top 10 items jo reorder level se neeche hain |

Dashboard ke cost/profit wale widgets sirf `Reports.ViewCost` wale users ko dikhen.

### 9.2 Reports (Date filter + Export Excel/PDF + Print)

**Inventory**
1. **Stock on Hand:** item/warehouse/category filter, `QtyOnHand`, `AvgCost`, `Value`.
2. **Stock Ledger (item-wise):** date range, Opening, har movement, **Running balance:**

```sql
SELECT "MovementDate", "MovementType", "ReferenceNo", "QtyBase",
       SUM("QtyBase") OVER (PARTITION BY "ItemId" ORDER BY "MovementDate", "Id") AS "RunningBalance"
FROM "StockMovements"
WHERE "ItemId" = @itemId AND "WarehouseId" = @wh
ORDER BY "MovementDate", "Id";
```
(Date range ho to Opening balance alag nikalo: `SUM(Qty) WHERE Date < FromDate`.)

3. **Stock Valuation:** `Σ(Qty × AvgCost)` category/warehouse ke hisaab se.
4. **Low/Reorder Stock:** `QtyOnHand <= ReorderLevel`, suggested order qty = `ReorderQty`.
5. **Dead/Slow Stock:** wo items jin ka `SaleIssue/ProductionConsume` pichle N din (30/60/90) mein nahi hua.
6. **Purchased vs Used vs Remaining:** period mein `Σ PurchaseReceipt`, `Σ ProductionConsume`, `Σ SaleIssue`, aur closing. Yeh aap ka asli sawal hai, aur ledger se hi nikalta hai.

**Purchase**
7. Supplier-wise purchase, item-wise purchase, **Pending PO** (ordered − received), price trend (item ka rate supplier/date ke saath).

**Sales**
8. Customer-wise/item-wise sales, **Pending Deliveries**, **Profit Margin:** `Σ(LineTotal − CostAtSale × Qty)` aur margin % (sirf ViewCost).

**Production**
9. **Material Variance** (BOM standard vs actual), **Wastage/Scrap report**, **Cost per unit**, **Yield %**.

**Finance**
10. **Customer/Supplier Ledger**, **Outstanding Aging** (0–30, 31–60, 61–90, 90+ din `DueDate` ke hisaab se).

**Audit**
11. User activity log, stock adjustment log.

**Implementation tip:** reports ke liye alag `ReportService`. Heavy reports mein raw SQL/Dapper, aur har report ka ek hi shared filter ViewModel aur Excel export helper. Is se 11 reports 2 din mein ban jati hain.

---

## 10. UI Conventions (Waqt Bachane Ke Liye)
- Ek hi layout (sidebar menu module-wise, permission ke hisaab se hide).
- Har master ke liye: List (DataTable) + Create/Edit (modal ya page).
- Har document ke liye: Header form, **Lines grid** (JS se add/remove row, Select2 se item search), status badge, aur action buttons (Approve/Post/Cancel/Print) jo status aur permission ke hisaab se dikhen.
- Server-side validation ke errors form par dikhao.
- Posted documents sirf-parhne (read-only) ho.
- Print: `@media print` CSS ya QuestPDF.

---

## 11. Validation Aur Business Rules (Checklist)
1. Qty > 0, price >= 0, tax 0–100.
2. Posted/Approved document edit nahi hota. Sirf Cancel/Reverse hota hai.
3. Stock kam ho to OUT post nahi hoga (jab tak setting allow na kare).
4. GRN qty tolerance, Delivery qty `<= SO pending`, Payment `<= outstanding`.
5. Inactive item/customer/supplier par naya document nahi banta.
6. BOM mein ek component dobara nahi aa sakta, aur BOM mein item khud apna component nahi ho sakta.
7. Production Order ke liye active BOM zaroori hai.
8. Backdated posting (purani date mein) sirf Admin kare, ya period lock rakho.
9. Har money/qty calculation server par ho.

---

## 12. Testing Plan

**Unit tests (xUnit), zaroori:**
- WAC calculation (multiple IN, OUT ke baad average same rehta hai, zero stock ke baad reset).
- UoM conversion (Gross → Pcs, cost per base unit).
- Negative stock block aur allow dono settings.
- BOM requirement (scrap % ke saath) aur multi-level explosion, cycle detection.
- Production unit cost (scrap ke saath).
- GRN freight allocation, PO status transitions.
- Reversal: cancel ke baad balance wapas purane level par.

**Integration tests (kam se kam):**
- Poora Purchase flow, Sales flow, Production flow (in-memory/Testcontainers PostgreSQL).
- Concurrency: do parallel OUT requests, ek fail hona chahiye.

**Manual UAT script (Day 18):** asli users ke saath 10 scenarios (Section 16 mein).

---

## 13. Security Checklist
- HTTPS sirf, cookie `Secure`/`HttpOnly`/`SameSite`, anti-forgery tokens (MVC mein `[ValidateAntiForgeryToken]`).
- Har action par permission check. Sirf menu hide karna kaafi nahi.
- Server-side authorization har jagah, aur ID guess karke dusre ka data dekhna mumkin na ho.
- Password policy, lockout, admin ka default password pehle login par badalna.
- Connection string/secrets environment variable ya user-secrets mein, code mein nahi.
- SQL injection se bachne ke liye raw SQL mein hamesha parameters.
- Errors user ko generic dikhao, detail Serilog mein.

---

## 14. Deployment, Backup Aur Data Migration

**Deployment (option A, Docker):** `docker-compose.yml` mein `web` (ASP.NET) + `db` (PostgreSQL, volume ke saath) + reverse proxy (Nginx/Caddy, HTTPS). **Option B:** Windows server par IIS + PostgreSQL/SQL Server.

**Backup:**
- Roz raat `pg_dump` (ya SQL Server backup) ka scheduled script (cron/Task Scheduler), 14–30 din ki retention, aur kisi dusri jagah/cloud par copy.
- **Hafte mein ek baar restore test** karo. Warna backup par bharosa nahi karna chahiye.

**Data Migration (Day 17):**
1. Items, Suppliers, Customers ko Excel template se import karo.
2. Opening Stock: physical count karke warehouse-wise qty aur cost lo, phir import karo.
3. Opening balances (receivable/payable) master mein.
4. Import ke baad "Stock on Hand" report purane record se match karo.

---

## 15. Din-ba-Din Plan (18 Working Days)

### Week 1: Foundation + Inventory Core

| Din | Kaam | Deliverable / Done jab... |
|---|---|---|
| **D1** | Solution setup (3 projects), PostgreSQL, EF Core, Identity, base entities, soft delete filter, Serilog, template layout, Git repo | App chalti hai, login page aata hai, migration lagti hai |
| **D2** | Roles/Permissions (role claims, policy handler), User management screens, Audit log (SaveChanges), DocumentSequence service, Settings, seed data | Admin user banata hai, role permission set karta hai, audit entry banti hai |
| **D3** | Master: UoM, ItemCategories, Warehouses, **Items + ItemUoms** (grid), UomService | Item create hota hai, Gross → Pcs conversion test pass |
| **D4** | Suppliers, Customers (credit limit, terms, opening balance), Excel import (Items/Suppliers/Customers) | Excel se 100 items import hote hain |
| **D5** | **StockService** (WAC, negative check, concurrency), StockMovement/Balance, Opening Stock screen, unit tests | WAC aur reversal tests pass, opening stock se balance banta hai |
| **D6** | Stock Adjustment, Stock Transfer, Stock on Hand report, Stock Ledger report (running balance), Low stock | Adjustment aur transfer ledger mein sahi dikhte hain |

**Week 1 ka milestone:** Items, stock aur ledger kaam kar rahe hain. Sunday ko review karo.

### Week 2: Purchase + Sales + Production

| Din | Kaam | Deliverable |
|---|---|---|
| **D7** | Purchase Order (create, edit, approve, cancel, totals, status flow), PO print | PO ka poora status flow chalta hai |
| **D8** | GRN (from PO, partial receive, tolerance, freight allocation, post/cancel), Supplier Payment + allocation, supplier ledger | GRN se stock barhta hai, PO status badalta hai, payable sahi |
| **D9** | Sales Order (create, confirm, credit limit check, availability/shortfall view) | SO confirm par shortfall dikhta hai |
| **D10** | Delivery (post, CostAtSale), Invoice (from delivery), Customer Payment + allocation, customer ledger | Sale se stock kam hota hai, invoice aur receivable sahi |
| **D11** | **BOM** (header + lines, versioning, new version, explosion, cycle check), BOM screens | Multi-level explosion sahi requirement deta hai |
| **D12** | **Production Order** (planned → released → issue → complete), cost/unit, scrap, return material, shortage/purchase suggestion | Poora production flow, aur unit cost scrap ke saath sahi |

**Week 2 ka milestone:** Teeno business flows (purchase, sale, production) end-to-end chal rahe hain.

### Week 3: Reports + Quality + Launch

| Din | Kaam | Deliverable |
|---|---|---|
| **D13** | (Should) Purchase/Sales Return, Production reports (variance, wastage, yield, cost/unit), SO → Production Order shortcut | Reports ke numbers hand-calculation se match karte hain |
| **D14** | **Dashboard** (KPI cards + 6 charts), permission ke hisaab se widgets | Dashboard chalta hai, cost widgets role ke mutabiq chhupte hain |
| **D15** | Baqi reports (purchase, sales, finance aging, purchased-used-remaining, dead stock, profit), Excel export, PDF (PO, Invoice) | 11 reports, filters aur export ke saath |
| **D16** | Integration tests, concurrency test, security checklist, bug fixing, performance (indexes), stock consistency check tool | Tests green, security checklist poori |
| **D17** | Production server/Docker deploy, HTTPS, backup script + restore test, data migration (items, opening stock, balances), user accounts | Live server par system, data load, backup test pass |
| **D18** | UAT (asli users, 10 scenarios), training (role-wise 30 min), user guide (short PDF), bug fixes, **go-live** | Sign-off, aur go-live checklist poori |

### Buffer ke usool
- Har din ke aakhir mein 30 minute **demo + commit**. Kaam half na chhoro.
- Agar koi din 1 din late ho to "Should" items (returns, PDF, import) pehle kaato. "Must" ko kabhi nahi.
- Sunday ko sirf review/chhote fixes (zaroorat ho to).

---

## 16. UAT Scenarios (Day 18)
1. Naya item banao (Gross UoM ke saath), supplier banao, PO banao aur approve karo.
2. PO ka partial GRN lo, stock check karo, aur baaqi qty ka dusra GRN lo, PO Received ho.
3. Supplier ko partial payment do, aur ledger check karo.
4. BOM banao, 5000 Pcs ka Production Order banao, material issue karo.
5. Production complete karo (good + scrap), unit cost check karo, aur FG stock barhe.
6. SO banao jo FG stock se zyada ho, shortfall dikhe, Production Order shortcut chale.
7. Delivery post karo, invoice banao, partial payment lo, aur aging dekho.
8. Stock adjustment karo (damage), audit log mein entry check karo.
9. Store keeper se cost report kholo, access denied aana chahiye.
10. Posted GRN cancel karo, stock wapas ghate, aur ledger mein reverse entry dikhe.

---

## 17. Agar 2 Developers Hon
- **Dev A:** Auth, Masters, StockService, Inventory, Production, BOM.
- **Dev B:** Purchase, Sales, Payments, Reports, Dashboard.
- **Pehle 2 din** dono saath (D1–D2 foundation), phir parallel. Is se kaam taqreeban 12–13 din mein ho sakta hai, aur bacha hua waqt testing/UAT ko do.

---

## 18. Risks Aur Un Ka Hal

| Risk | Asar | Hal |
|---|---|---|
| Scope creep (naye feature maangna) | Deadline fail | Section 2 ki list freeze, naye maangey hue feature Phase 2 mein |
| UoM/BOM requirements baad mein badalna | Bara rework | D3 aur D11 se pehle user se confirm |
| Stock mismatch | Aitemaad khatam | Ledger-only design + consistency check + tests |
| Concurrency (do store keepers) | Galat stock | Version token + transaction + retry message |
| Purana data kharab/adhoora | Migration late | Excel template D4 mein hi do, users se count D10 se karwana shuru karo |
| User training kam | System use nahi hoga | Role-wise 30 min training, short guide, pehle hafte support |
| Backup na ho | Data loss | D17 mein backup + restore test lazmi |

---

## 19. Phase 2 (Go-Live Ke Baad)
1. Batch/Dye-lot tracking (color consistency, lot-wise stock aur traceability).
2. Barcode/QR labels aur scanner support.
3. Multi-level approval workflow, Purchase Request, Quotation.
4. Email/WhatsApp notifications (low stock, due invoices), Hangfire jobs.
5. Mobile-friendly store keeper app (PWA).
6. Multi-currency (import).
7. Tally/QuickBooks integration ya Accounting module (GL).
8. Production planning (MRP): demand ke hisaab se auto purchase/production suggestions.
9. FIFO costing option.
10. Machine/labor time tracking aur OEE.

---

## 20. Go-Live Checklist
- [ ] Production DB par migrations lagi hain, seed data hai
- [ ] Admin password badla gaya, roles/users bane
- [ ] Opening stock aur balances load, Stock on Hand purane record se match
- [ ] Backup script chal rahi hai, restore test hua
- [ ] HTTPS aur secrets environment mein
- [ ] 10 UAT scenarios pass
- [ ] Users ki training ho gayi, short guide de di gayi
- [ ] Support contact aur bug report ka tareeqa tay hai
- [ ] Phase 2 backlog likha hua hai

---

## 21. Mujhe Confirm Karna Hai (Development Shuru Karne Se Pehle)
1. Kitne users hain, aur kitni warehouses/locations hain?
2. Tax format (Pakistan Sales Tax / India GST) ka koi khaas invoice layout chahiye?
3. Labor/overhead cost manual enter hogi (is plan mein yahi hai) ya machine/time ke hisaab se?
4. Kya BOM ek **batch** ke hisaab se hoti hai (jaise 1000 Pcs) ya **per piece**? (Plan mein batch hai.)
5. Negative stock ki ijazat deni hai ya nahi?
6. Kya aap ko dye-lot tracking pehle din se chahiye? (Chahiye to 3 hafte se zyada lagenge.)
