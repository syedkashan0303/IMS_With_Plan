using System.ComponentModel.DataAnnotations;
using IMS.Core.Domain.Masters;
using IMS.Core.Enums;
using IMS.Service.Sales;
using IMS.Web.Models;

namespace IMS.Web.ViewModels;

/// <summary>Sales order grid.</summary>
public sealed class SalesOrderListViewModel
{
    public FilterBarModel Filter { get; init; } = new();
}

/// <summary>Create/edit screen of a sales order.</summary>
public sealed class SalesOrderEditorViewModel
{
    /// <summary>Zero when the order is new.</summary>
    public int Id { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Select a customer.")]
    public int CustomerId { get; set; }

    public TradeScope OrderScope { get; set; } = TradeScope.National;

    [StringLength(80)]
    public string Country { get; set; } = "Pakistan";

    [StringLength(10)]
    public string CurrencyCode { get; set; } = "PKR";

    public DateTime OrderDate { get; set; } = DateTime.Today;

    public DateTime? DeliveryDate { get; set; }

    [StringLength(500, ErrorMessage = "Remarks cannot be longer than 500 characters.")]
    public string? Remarks { get; set; }

    public IReadOnlyList<SalesCustomerOption> Customers { get; set; } = Array.Empty<SalesCustomerOption>();

    /// <summary>Items with stock availability; also serialized for the lines grid.</summary>
    public IReadOnlyList<SalesItemOption> Items { get; set; } = Array.Empty<SalesItemOption>();

    public decimal DefaultTaxPercent { get; set; }

    public List<SalesOrderLineEditViewModel> Lines { get; set; } = new();
}

/// <summary>
/// One entry row of the order grid. Deliberately has no data annotations: untouched rows stay
/// empty and are skipped, while the service validates everything that is actually submitted.
/// </summary>
public sealed class SalesOrderLineEditViewModel
{
    public int ItemId { get; set; }

    public int UomId { get; set; }

    public decimal Qty { get; set; }

    public decimal UnitPrice { get; set; }

    public decimal? UnitPricePkr { get; set; }

    public decimal DiscountPercent { get; set; }

    public decimal TaxPercent { get; set; }
}

public sealed class SalesOrderDetailsViewModel
{
    public SalesOrderDetails Details { get; init; } = null!;
}

public sealed class SalesOrderPrintViewModel
{
    public SalesOrderDetails Details { get; init; } = null!;

    public string CompanyName { get; init; } = "Button Company";

    public string? CompanyAddress { get; init; }

    public string? CompanyPhone { get; init; }
}

/// <summary>Delivery grid.</summary>
public sealed class DeliveryListViewModel
{
    public FilterBarModel Filter { get; init; } = new();
}

/// <summary>Screen to deliver full or partial lines of a confirmed sales order.</summary>
public sealed class SalesOrderDeliverViewModel
{
    public int SoId { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Select a warehouse.")]
    public int WarehouseId { get; set; }

    public DateTime Date { get; set; } = DateTime.Today;

    [StringLength(50, ErrorMessage = "Vehicle number cannot exceed 50 characters.")]
    public string? VehicleNo { get; set; }

    [StringLength(500, ErrorMessage = "Remarks cannot be longer than 500 characters.")]
    public string? Remarks { get; set; }

    public SoDeliveryPreparation? Preparation { get; set; }

    public IReadOnlyList<Warehouse> Warehouses { get; set; } = Array.Empty<Warehouse>();

    public IReadOnlyList<DeliverableSalesOrderOption> DeliverableOrders { get; set; } =
        Array.Empty<DeliverableSalesOrderOption>();

    public List<SalesOrderDeliverLineViewModel> Lines { get; set; } = new();
}

/// <summary>One line of the delivery form. A quantity of 0 keeps the line pending on the order.</summary>
public sealed class SalesOrderDeliverLineViewModel
{
    public int SoLineId { get; set; }

    public decimal Qty { get; set; }
}

public sealed class DeliveryDetailsViewModel
{
    public DeliveryDetails Details { get; init; } = null!;

    /// <summary>True when the user may see cost and profit figures.</summary>
    public bool ShowCost { get; init; }
}

/// <summary>Invoice grid.</summary>
public sealed class InvoiceListViewModel
{
    public FilterBarModel Filter { get; init; } = new();
}

/// <summary>Screen that turns a posted delivery into an invoice.</summary>
public sealed class InvoiceCreateViewModel
{
    public int DeliveryId { get; set; }

    public DateTime Date { get; set; } = DateTime.Today;

    [StringLength(500, ErrorMessage = "Remarks cannot be longer than 500 characters.")]
    public string? Remarks { get; set; }

    public IReadOnlyList<InvoiceableDeliveryOption> Deliveries { get; set; } =
        Array.Empty<InvoiceableDeliveryOption>();
}

public sealed class InvoiceInstallmentInputViewModel
{
    public DateTime Date { get; set; } = DateTime.Today;

    [Range(0.01, 1000000000d, ErrorMessage = "The payment amount must be more than zero and not more than 1,000,000,000.")]
    public decimal Amount { get; set; }

    public PaymentMethod Method { get; set; } = PaymentMethod.Cash;

    [StringLength(50, ErrorMessage = "Reference cannot be longer than 50 characters.")]
    public string? RefNo { get; set; }

    public DateTime? NextPaymentDate { get; set; }

    [StringLength(500, ErrorMessage = "Remarks cannot be longer than 500 characters.")]
    public string? Remarks { get; set; }
}

public sealed class InvoiceDetailsViewModel
{
    public InvoiceDetails Details { get; init; } = null!;

    public bool ShowCost { get; init; }

    public InvoiceInstallmentInputViewModel NewPayment { get; set; } = new();
}

/// <summary>Customer payment grid.</summary>
public sealed class CustomerPaymentListViewModel
{
    public FilterBarModel Filter { get; init; } = new();
}

/// <summary>Create screen of a customer payment.</summary>
public sealed class CustomerPaymentEditorViewModel
{
    [Range(1, int.MaxValue, ErrorMessage = "Select a customer.")]
    public int CustomerId { get; set; }

    public DateTime Date { get; set; } = DateTime.Today;

    [Range(0.01, 1000000000d, ErrorMessage = "The payment amount must be more than zero and not more than 1,000,000,000.")]
    public decimal Amount { get; set; }

    public PaymentMethod Method { get; set; } = PaymentMethod.Cash;

    [StringLength(50, ErrorMessage = "Reference cannot be longer than 50 characters.")]
    public string? RefNo { get; set; }

    public DateTime? NextPaymentDate { get; set; }

    [StringLength(500, ErrorMessage = "Remarks cannot be longer than 500 characters.")]
    public string? Remarks { get; set; }

    public IReadOnlyList<SalesCustomerOption> Customers { get; set; } =
        Array.Empty<SalesCustomerOption>();

    public IReadOnlyList<CustomerOutstandingInvoice> OutstandingInvoices { get; set; } =
        Array.Empty<CustomerOutstandingInvoice>();

    public List<CustomerPaymentAllocationEditViewModel> Allocations { get; set; } = new();
}

/// <summary>Amount of the customer payment entered against one outstanding invoice.</summary>
public sealed class CustomerPaymentAllocationEditViewModel
{
    public int InvoiceId { get; set; }

    public decimal Amount { get; set; }
}

public sealed class CustomerPaymentDetailsViewModel
{
    public CustomerPaymentDetails Details { get; init; } = null!;
}

/// <summary>Customer ledger with opening, running and closing receivable.</summary>
public sealed class CustomerLedgerViewModel
{
    public int CustomerId { get; init; }

    public DateTime? From { get; init; }

    public DateTime? To { get; init; }

    public IReadOnlyList<SalesCustomerOption> Customers { get; init; } = Array.Empty<SalesCustomerOption>();

    public CustomerLedgerPage? Page { get; init; }
}
