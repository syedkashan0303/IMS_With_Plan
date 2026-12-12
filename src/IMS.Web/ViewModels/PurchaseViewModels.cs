using System.ComponentModel.DataAnnotations;
using IMS.Core.Domain.Masters;
using IMS.Core.Enums;
using IMS.Service.Purchase;
using IMS.Web.Models;

namespace IMS.Web.ViewModels;

/// <summary>Purchase order grid.</summary>
public sealed class PurchaseOrderListViewModel
{
    public FilterBarModel Filter { get; init; } = new();
}

/// <summary>Create/edit screen of a purchase order.</summary>
public sealed class PurchaseOrderEditorViewModel
{
    /// <summary>Zero when the order is new.</summary>
    public int Id { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Select a supplier.")]
    public int SupplierId { get; set; }

    public TradeScope OrderScope { get; set; } = TradeScope.National;

    [StringLength(80)]
    public string Country { get; set; } = "Pakistan";

    [StringLength(10)]
    public string CurrencyCode { get; set; } = "PKR";

    public DateTime OrderDate { get; set; } = DateTime.Today;

    public DateTime? ExpectedDate { get; set; }

    [StringLength(500, ErrorMessage = "Remarks cannot be longer than 500 characters.")]
    public string? Remarks { get; set; }

    public IReadOnlyList<Supplier> Suppliers { get; set; } = Array.Empty<Supplier>();

    /// <summary>Items and their purchase units; also serialized for the lines grid.</summary>
    public IReadOnlyList<PurchaseItemOption> Items { get; set; } = Array.Empty<PurchaseItemOption>();

    public decimal DefaultTaxPercent { get; set; }

    /// <summary>Last received base-unit cost per item for the selected supplier (plan §8.4).</summary>
    public IReadOnlyDictionary<int, decimal> LastPricesByItem { get; set; } =
        new Dictionary<int, decimal>();

    public List<PurchaseOrderLineEditViewModel> Lines { get; set; } = new();
}

/// <summary>
/// One entry row of the order grid. Deliberately has no data annotations: untouched rows stay
/// empty and are skipped, while the service validates everything that is actually submitted.
/// </summary>
public sealed class PurchaseOrderLineEditViewModel
{
    public int ItemId { get; set; }

    public int UomId { get; set; }

    public decimal Qty { get; set; }

    public decimal UnitPrice { get; set; }

    public decimal? UnitPricePkr { get; set; }

    public decimal TaxPercent { get; set; }
}

public sealed class PurchaseOrderDetailsViewModel
{
    public PurchaseOrderDetails Details { get; init; } = null!;

    /// <summary>True when the signed-in user may book a single line as received from this screen.</summary>
    public bool CanReceiveLines { get; init; }

    /// <summary>Warehouses offered for one-click line receiving; empty when the order cannot receive.</summary>
    public IReadOnlyList<Warehouse> Warehouses { get; init; } = Array.Empty<Warehouse>();

    public int? PoPaymentId { get; init; }

    public SupplierPaymentStatus? PaymentStatus { get; init; }
}

public sealed class PurchaseOrderPrintViewModel
{
    public PurchaseOrderDetails Details { get; init; } = null!;

    public string CompanyName { get; init; } = "Button Company";

    public string? CompanyAddress { get; init; }

    public string? CompanyPhone { get; init; }
}

/// <summary>Screen to receive full or partial lines against an approved purchase order.</summary>
public sealed class PurchaseOrderReceiveViewModel
{
    public int PoId { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Select a destination warehouse.")]
    public int WarehouseId { get; set; }

    public DateTime ReceiptDate { get; set; } = DateTime.Today;

    [StringLength(50, ErrorMessage = "Supplier invoice number cannot exceed 50 characters.")]
    public string? SupplierInvoiceNo { get; set; }

    [Range(0, double.MaxValue, ErrorMessage = "Other charges cannot be negative.")]
    public decimal OtherCharges { get; set; }

    /// <summary>Goods value in PKR entered by the user when receiving an international PO.</summary>
    public decimal? GoodsTotalPkr { get; set; }

    [StringLength(500, ErrorMessage = "Remarks cannot be longer than 500 characters.")]
    public string? Remarks { get; set; }

    public PoReceivePreparation? Preparation { get; set; }

    public IReadOnlyList<Warehouse> Warehouses { get; set; } = Array.Empty<Warehouse>();

    public IReadOnlyList<ExpenseTypeOption> ExpenseTypes { get; set; } = Array.Empty<ExpenseTypeOption>();

    public IReadOnlyList<ReceivablePurchaseOrderOption> ReceivableOrders { get; set; } =
        Array.Empty<ReceivablePurchaseOrderOption>();

    public List<PurchaseOrderReceiveLineViewModel> Lines { get; set; } = new();

    public List<PurchaseOrderReceiveExpenseViewModel> Expenses { get; set; } = new();
}

public sealed class PurchaseOrderReceiveExpenseViewModel
{
    public int ExpenseTypeId { get; set; }

    public string? PartyName { get; set; }

    public string? BillNo { get; set; }

    public decimal Amount { get; set; }

    public bool AddToSupplierPayment { get; set; }

    public string? Remarks { get; set; }
}

/// <summary>
/// One line of the PO receive form. Setting <see cref="Qty"/> to 0 keeps the line pending on the PO.
/// </summary>
public sealed class PurchaseOrderReceiveLineViewModel
{
    public int PoLineId { get; set; }

    public decimal Qty { get; set; }

    public decimal UnitPrice { get; set; }
}

public sealed class GoodsReceiptListViewModel
{
    public FilterBarModel Filter { get; init; } = new();
}

public sealed class GoodsReceiptDetailsViewModel
{
    public GoodsReceiptDetails Details { get; init; } = null!;

    public bool ShowCost { get; init; }
}

/// <summary>Supplier payment grid.</summary>
public sealed class SupplierPaymentListViewModel
{
    public FilterBarModel Filter { get; init; } = new();
}

/// <summary>Create screen of a supplier payment.</summary>
public sealed class SupplierPaymentEditorViewModel
{
    [Range(1, int.MaxValue, ErrorMessage = "Select a supplier.")]
    public int SupplierId { get; set; }

    public DateTime Date { get; set; } = DateTime.Today;

    [Range(0.01, 1000000000d, ErrorMessage = "The payment amount must be more than zero and not more than 1,000,000,000.")]
    public decimal Amount { get; set; }

    public PaymentMethod Method { get; set; } = PaymentMethod.Cash;

    [StringLength(50, ErrorMessage = "Reference cannot be longer than 50 characters.")]
    public string? RefNo { get; set; }

    [StringLength(500, ErrorMessage = "Remarks cannot be longer than 500 characters.")]
    public string? Remarks { get; set; }

    public IReadOnlyList<Supplier> Suppliers { get; set; } = Array.Empty<Supplier>();

    public IReadOnlyList<SupplierOutstandingGrn> OutstandingReceipts { get; set; } =
        Array.Empty<SupplierOutstandingGrn>();

    public List<SupplierPaymentAllocationEditViewModel> Allocations { get; set; } = new();
}

/// <summary>Amount of the payment entered against one outstanding goods receipt.</summary>
public sealed class SupplierPaymentAllocationEditViewModel
{
    public int GrnId { get; set; }

    public decimal Amount { get; set; }
}

public sealed class SupplierPaymentDetailsViewModel
{
    public SupplierPaymentDetails Details { get; init; } = null!;
}

public sealed class PurchaseOrderPaymentDetailsViewModel
{
    public PurchaseOrderPaymentDetails Details { get; init; } = null!;

    public AddPoPaymentInstallmentInput NewPayment { get; set; } = new();
}

public sealed class AddPoPaymentInstallmentInput
{
    public DateTime Date { get; set; } = DateTime.Today;

    [Range(0.01, 1000000000d, ErrorMessage = "The payment amount must be more than zero and not more than 1,000,000,000.")]
    public decimal Amount { get; set; }

    public PaymentMethod Method { get; set; } = PaymentMethod.Cash;

    [StringLength(50, ErrorMessage = "Reference cannot be longer than 50 characters.")]
    public string? RefNo { get; set; }

    [StringLength(500, ErrorMessage = "Remarks cannot be longer than 500 characters.")]
    public string? Remarks { get; set; }
}

/// <summary>Supplier ledger with opening, running and closing payable.</summary>
public sealed class SupplierLedgerViewModel
{
    public int SupplierId { get; init; }

    public DateTime? From { get; init; }

    public DateTime? To { get; init; }

    public IReadOnlyList<Supplier> Suppliers { get; init; } = Array.Empty<Supplier>();

    public SupplierLedgerPage? Page { get; init; }
}
