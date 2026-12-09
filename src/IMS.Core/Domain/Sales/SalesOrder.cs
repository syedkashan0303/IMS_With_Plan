using IMS.Core.Domain.Common;
using IMS.Core.Domain.Masters;
using IMS.Core.Enums;

namespace IMS.Core.Domain.Sales;

/// <summary>
/// Sales order header (plan §5.5 and §8.5). Lines carry the ordered quantity in the sales UoM and in
/// the base unit, so delivery never depends on the item master changing later.
/// </summary>
public class SalesOrder : BaseEntity
{
    public string SoNo { get; set; } = string.Empty;

    public int CustomerId { get; set; }

    public Customer? Customer { get; set; }

    public DateTime OrderDate { get; set; }

    /// <summary>Requested delivery date from the customer.</summary>
    public DateTime? DeliveryDate { get; set; }

    public SalesOrderStatus Status { get; set; } = SalesOrderStatus.Draft;

    /// <summary>Sum of the line values after discount, excluding tax.</summary>
    public decimal SubTotal { get; set; }

    public decimal TaxTotal { get; set; }

    public decimal Total { get; set; }

    public string? Remarks { get; set; }

    public int? ConfirmedByUserId { get; set; }

    public DateTime? ConfirmedAtUtc { get; set; }

    public ICollection<SalesOrderLine> Lines { get; set; } = new List<SalesOrderLine>();
}
