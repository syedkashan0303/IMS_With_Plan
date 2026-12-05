using System.ComponentModel.DataAnnotations;
using IMS.Core.Domain.Masters;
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

    public DateTime OrderDate { get; set; } = DateTime.Today;

    public DateTime? ExpectedDate { get; set; }

    [StringLength(500, ErrorMessage = "Remarks cannot be longer than 500 characters.")]
    public string? Remarks { get; set; }

    public IReadOnlyList<Supplier> Suppliers { get; set; } = Array.Empty<Supplier>();

    /// <summary>Items and their purchase units; also serialized for the lines grid.</summary>
    public IReadOnlyList<PurchaseItemOption> Items { get; set; } = Array.Empty<PurchaseItemOption>();

    public decimal DefaultTaxPercent { get; set; }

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

    public decimal TaxPercent { get; set; }
}

public sealed class PurchaseOrderDetailsViewModel
{
    public PurchaseOrderDetails Details { get; init; } = null!;
}
