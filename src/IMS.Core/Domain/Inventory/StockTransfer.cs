using IMS.Core.Domain.Common;
using IMS.Core.Enums;

namespace IMS.Core.Domain.Inventory;

/// <summary>
/// Stock transfer between two warehouses (plan §5.3 and §8.3). The transfer is saved as a draft and
/// posted later; posting writes a TransferOut and a TransferIn movement at the same cost.
/// </summary>
public class StockTransfer : BaseEntity
{
    public string TransferNo { get; set; } = string.Empty;

    public DateTime Date { get; set; }

    public int FromWarehouseId { get; set; }

    public int ToWarehouseId { get; set; }

    public StockDocumentStatus Status { get; set; } = StockDocumentStatus.Draft;

    public decimal TotalQty { get; set; }

    public string? Remarks { get; set; }

    public ICollection<StockTransferLine> Lines { get; set; } = new List<StockTransferLine>();
}
