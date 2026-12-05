using System.ComponentModel.DataAnnotations;
using IMS.Core.Domain.Masters;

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
