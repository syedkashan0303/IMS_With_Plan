using System.ComponentModel.DataAnnotations;
using IMS.Core.Domain.Masters;
using IMS.Service.Production;
using IMS.Web.Models;

namespace IMS.Web.ViewModels;

public sealed class BomListViewModel
{
    public FilterBarModel Filter { get; init; } = new();

    public BomSummary Summary { get; init; } = new(0, 0, 0);
}

public sealed class BomEditorViewModel
{
    public int Id { get; set; }

    public int Version { get; set; } = 1;

    public string? BomCode { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Select a finished or semi-finished item.")]
    public int FinishedItemId { get; set; }

    [Range(0.0001, 1000000, ErrorMessage = "Batch output quantity must be greater than zero.")]
    public decimal OutputQtyBase { get; set; } = 1000m;

    public DateTime EffectiveFrom { get; set; } = DateTime.Today;

    public bool IsActive { get; set; } = true;

    [StringLength(500)]
    public string? Notes { get; set; }

    public IReadOnlyList<BomItemOption> FinishedItems { get; set; } = Array.Empty<BomItemOption>();

    public IReadOnlyList<BomItemOption> ComponentItems { get; set; } = Array.Empty<BomItemOption>();

    public List<BomLineEditViewModel> Lines { get; set; } = new();
}

public sealed class BomLineEditViewModel
{
    public int ComponentItemId { get; set; }

    public decimal QtyBase { get; set; }

    public decimal ScrapPercent { get; set; }

    public string? Remarks { get; set; }
}

public sealed class BomDetailsViewModel
{
    public BomDetails Details { get; init; } = null!;
}

public sealed class BomExplosionViewModel
{
    public int FinishedItemId { get; set; }

    public decimal TargetQtyBase { get; set; } = 1000m;

    public IReadOnlyList<BomItemOption> FinishedItems { get; set; } = Array.Empty<BomItemOption>();

    public BomExplosionResult? Result { get; set; }
}

public sealed class ProductionOrderListViewModel
{
    public FilterBarModel Filter { get; init; } = new();
}

public sealed class ProductionOrderCreateViewModel
{
    [Range(1, int.MaxValue, ErrorMessage = "Select a finished item.")]
    public int FinishedItemId { get; set; }

    [Range(0.0001, 1000000, ErrorMessage = "Planned quantity must be greater than zero.")]
    public decimal PlannedQtyBase { get; set; } = 1000m;

    public DateTime OrderDate { get; set; } = DateTime.Today;

    public DateTime? PlannedStart { get; set; }

    public DateTime? PlannedEnd { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Select a source warehouse.")]
    public int SourceWarehouseId { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Select an output warehouse.")]
    public int OutputWarehouseId { get; set; }

    public int? SalesOrderId { get; set; }

    public string? SalesOrderNo { get; set; }

    [StringLength(500)]
    public string? Remarks { get; set; }

    public IReadOnlyList<BomItemOption> FinishedItems { get; set; } = Array.Empty<BomItemOption>();

    public IReadOnlyList<Warehouse> Warehouses { get; set; } = Array.Empty<Warehouse>();
}

public sealed class ProductionOrderDetailsViewModel
{
    public ProductionOrderDetails Details { get; init; } = null!;

    public bool ShowCost { get; init; }
}

public sealed class ProductionMaterialMovementViewModel
{
    public int ProdOrderId { get; set; }

    public DateTime MovementDate { get; set; } = DateTime.Today;

    [StringLength(300)]
    public string? Remarks { get; set; }

    public ProductionOrderDetails? Order { get; set; }

    public List<ProductionMaterialMovementLineViewModel> Lines { get; set; } = new();
}

public sealed class ProductionMaterialMovementLineViewModel
{
    public int ItemId { get; set; }

    public decimal QtyBase { get; set; }
}

public sealed class ProductionOrderCompleteViewModel
{
    public int ProdOrderId { get; set; }

    public DateTime CompletionDate { get; set; } = DateTime.Today;

    [Range(0.0001, 1000000, ErrorMessage = "Good output quantity must be greater than zero.")]
    public decimal GoodQtyBase { get; set; }

    [Range(0, 1000000, ErrorMessage = "Scrap quantity cannot be negative.")]
    public decimal ScrapQtyBase { get; set; }

    [Range(0, 1000000000, ErrorMessage = "Labor cost cannot be negative.")]
    public decimal LaborCost { get; set; }

    [Range(0, 1000000000, ErrorMessage = "Overhead cost cannot be negative.")]
    public decimal OverheadCost { get; set; }

    [StringLength(500)]
    public string? Remarks { get; set; }

    public ProductionOrderDetails? Order { get; set; }
}
