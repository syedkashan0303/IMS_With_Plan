using IMS.Core.Domain.Common;
using IMS.Core.Domain.Masters;
using IMS.Core.Enums;

namespace IMS.Core.Domain.Sales;

/// <summary>
/// Delivery of a sales order (plan §5.5 and §8.5). Posting it is the only step that issues stock, and
/// each line keeps the cost at the time of sale so profit can be reported later.
/// </summary>
public class Delivery : BaseEntity
{
    public string DeliveryNo { get; set; } = string.Empty;

    public int SoId { get; set; }

    public SalesOrder? So { get; set; }

    public int CustomerId { get; set; }

    public Customer? Customer { get; set; }

    /// <summary>Warehouse the goods leave.</summary>
    public int WarehouseId { get; set; }

    public Warehouse? Warehouse { get; set; }

    public DateTime Date { get; set; }

    public StockDocumentStatus Status { get; set; } = StockDocumentStatus.Draft;

    public string? VehicleNo { get; set; }

    public string? Remarks { get; set; }

    public DateTime? PostedAtUtc { get; set; }

    public ICollection<DeliveryLine> Lines { get; set; } = new List<DeliveryLine>();
}
