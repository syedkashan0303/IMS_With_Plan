using System.ComponentModel.DataAnnotations;
using IMS.Core.Domain.Masters;
using IMS.Core.Enums;
using IMS.Service.Inventory;
using IMS.Web.Models;

namespace IMS.Web.ViewModels;

/// <summary>Opening stock count sheet (plan §8.3).</summary>
public sealed class OpeningStockViewModel
{
    [Range(1, int.MaxValue, ErrorMessage = "Select a warehouse.")]
    public int WarehouseId { get; set; }

    /// <summary>Display only: opening stock always posts with today's date.</summary>
    public DateTime Date { get; set; } = DateTime.Today;

    public IReadOnlyList<Warehouse> Warehouses { get; set; } = Array.Empty<Warehouse>();

    public List<OpeningStockLineViewModel> Lines { get; set; } = new();
}

public sealed class OpeningStockLineViewModel
{
    public int ItemId { get; set; }

    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string BaseUom { get; set; } = string.Empty;

    /// <summary>Current balance of the item in the selected warehouse (read only).</summary>
    public decimal QtyOnHand { get; set; }

    public decimal AvgCost { get; set; }

    /// <summary>True once the item has an opening stock movement in this warehouse.</summary>
    public bool IsPosted { get; set; }

    [Range(
        typeof(decimal),
        "0",
        "99999999999999.9999",
        ErrorMessage = "Opening quantity cannot be negative.")]
    public decimal QtyBase { get; set; }

    [Range(
        typeof(decimal),
        "0",
        "99999999999999.9999",
        ErrorMessage = "Unit cost cannot be negative.")]
    public decimal UnitCost { get; set; }
}

/// <summary>Stock on Hand report (plan §9.2).</summary>
public sealed class StockOnHandViewModel
{
    public FilterBarModel Filter { get; init; } = new();

    /// <summary>Cost columns are only shown to users with <c>Reports.ViewCost</c>.</summary>
    public bool ShowCost { get; init; }

    public bool CanTransfer { get; init; }

    public StockOnHandSummary Summary { get; init; } = new(0, 0m, 0m);
}

/// <summary>Low stock report (plan §8.3 and §9.2).</summary>
public sealed class LowStockViewModel
{
    public FilterBarModel Filter { get; init; } = new();
}

/// <summary>Stock ledger report with opening and running balance (plan §9.2).</summary>
public sealed class StockLedgerViewModel
{
    public IReadOnlyList<InventoryItemOption> Items { get; init; } = Array.Empty<InventoryItemOption>();

    public IReadOnlyList<Warehouse> Warehouses { get; init; } = Array.Empty<Warehouse>();

    public int ItemId { get; init; }

    public int WarehouseId { get; init; }

    public DateTime From { get; init; } = DateTime.Today.AddMonths(-1);

    public DateTime To { get; init; } = DateTime.Today;

    public StockLedgerPage? Page { get; init; }

    public bool ShowCost { get; init; }

    public string? Error { get; init; }
}

/// <summary>Adjustment history grid.</summary>
public sealed class AdjustmentListViewModel
{
    public FilterBarModel Filter { get; init; } = new();

    public bool ShowCost { get; init; }
}

/// <summary>Stock adjustment entry: write off damaged/theft stock or record an opening balance.</summary>
public sealed class AdjustmentViewModel
{
    [Range(1, int.MaxValue, ErrorMessage = "Select a warehouse.")]
    public int WarehouseId { get; set; }

    /// <summary>Display only: adjustments always post with today's date.</summary>
    public DateTime Date { get; set; } = DateTime.Today;

    [Required(ErrorMessage = "Select a reason for the adjustment.")]
    public StockAdjustmentReason? Reason { get; set; }

    [StringLength(500, ErrorMessage = "Remarks cannot be longer than 500 characters.")]
    public string? Remarks { get; set; }

    public IReadOnlyList<Warehouse> Warehouses { get; set; } = Array.Empty<Warehouse>();

    public IReadOnlyList<TransferEntryRow> AvailableItems { get; set; } = Array.Empty<TransferEntryRow>();

    public bool ShowCost { get; set; }

    public List<AdjustmentLineViewModel> Lines { get; set; } = new();
}

/// <summary>Request used by the AJAX call that loads the item sheet for a warehouse.</summary>
public sealed class AdjustmentSheetRequest
{
    public int WarehouseId { get; set; }
}

public sealed class AdjustmentLineViewModel
{
    public int ItemId { get; set; }

    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string BaseUom { get; set; } = string.Empty;

    /// <summary>Current quantity on hand before the adjustment (read only).</summary>
    public decimal SystemQty { get; set; }

    public decimal AvgCost { get; set; }

    /// <summary>Quantity to add (opening) or write off. Empty means the item is not adjusted.</summary>
    [Range(
        typeof(decimal),
        "0",
        "99999999999999.9999",
        ErrorMessage = "Quantity cannot be negative.")]
    public decimal? Qty { get; set; }

    /// <summary>Cost per base unit; used only when the reason is Opening / Balance forward.</summary>
    [Range(
        typeof(decimal),
        "0",
        "99999999999999.9999",
        ErrorMessage = "Unit cost cannot be negative.")]
    public decimal UnitCost { get; set; }
}

public sealed class AdjustmentDetailsViewModel
{
    public AdjustmentDetails Details { get; init; } = null!;

    public bool ShowCost { get; init; }
}

/// <summary>Transfer history grid.</summary>
public sealed class TransferListViewModel
{
    public FilterBarModel Filter { get; init; } = new();
}

/// <summary>
/// Move stock of one item from its current warehouse to another warehouse. The transfer posts
/// immediately; there is no draft or approval step.
/// </summary>
public sealed class TransferCreateViewModel
{
    [Range(1, int.MaxValue, ErrorMessage = "Select a source warehouse.")]
    public int FromWarehouseId { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Select a destination warehouse.")]
    public int ToWarehouseId { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "The item could not be determined.")]
    public int ItemId { get; set; }

    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string BaseUom { get; set; } = string.Empty;

    /// <summary>Quantity available in the source warehouse (read only).</summary>
    public decimal QtyOnHand { get; set; }

    public decimal AvgCost { get; set; }

    [Required(ErrorMessage = "Enter the quantity to move.")]
    [Range(
        typeof(decimal),
        "0.0001",
        "99999999999999.9999",
        ErrorMessage = "Quantity must be greater than zero.")]
    public decimal? QtyBase { get; set; }

    [StringLength(500, ErrorMessage = "Remarks cannot be longer than 500 characters.")]
    public string? Remarks { get; set; }

    public IReadOnlyList<Warehouse> Warehouses { get; set; } = Array.Empty<Warehouse>();

    public IReadOnlyList<TransferEntryRow> AvailableItems { get; set; } = Array.Empty<TransferEntryRow>();

    public bool ShowCost { get; set; }
}

public sealed class TransferDetailsViewModel
{
    public TransferDetails Details { get; init; } = null!;

    public bool ShowCost { get; init; }
}
