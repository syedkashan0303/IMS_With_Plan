using IMS.Core.Domain.Common;
using IMS.Core.Domain.Masters;
using IMS.Core.Domain.Sales;
using IMS.Core.Enums;

namespace IMS.Core.Domain.Production;

/// <summary>
/// Production order header (plan §5.6 and §8.6): Planned → Released → InProgress → Completed,
/// or Cancelled before any material is issued.
/// </summary>
public class ProductionOrder : BaseEntity
{
    public string ProdNo { get; set; } = string.Empty;

    public DateTime OrderDate { get; set; } = DateTime.Today;

    public int FinishedItemId { get; set; }

    public Item? FinishedItem { get; set; }

    public int BomId { get; set; }

    public BillOfMaterials? Bom { get; set; }

    public decimal PlannedQtyBase { get; set; }

    public ProductionOrderStatus Status { get; set; } = ProductionOrderStatus.Planned;

    public DateTime? PlannedStart { get; set; }

    public DateTime? PlannedEnd { get; set; }

    public int SourceWarehouseId { get; set; }

    public Warehouse? SourceWarehouse { get; set; }

    public int OutputWarehouseId { get; set; }

    public Warehouse? OutputWarehouse { get; set; }

    public decimal GoodQtyBase { get; set; }

    public decimal ScrapQtyBase { get; set; }

    public decimal MaterialCost { get; set; }

    public decimal LaborCost { get; set; }

    public decimal OverheadCost { get; set; }

    public decimal TotalCost { get; set; }

    public decimal UnitCost { get; set; }

    public int? SalesOrderId { get; set; }

    public SalesOrder? SalesOrder { get; set; }

    public string? Remarks { get; set; }

    public DateTime? ReleasedAtUtc { get; set; }

    public DateTime? CompletedAtUtc { get; set; }

    public ICollection<ProductionOrderMaterial> Materials { get; set; } = new List<ProductionOrderMaterial>();
}
