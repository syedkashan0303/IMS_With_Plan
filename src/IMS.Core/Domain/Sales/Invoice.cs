using IMS.Core.Domain.Common;
using IMS.Core.Domain.Masters;
using IMS.Core.Enums;

namespace IMS.Core.Domain.Sales;

/// <summary>
/// Customer invoice (plan §5.5 and §8.5). It is made from a delivery, so it always bills goods the
/// customer has already received. <see cref="PaidAmount"/> is driven by customer payments.
/// </summary>
public class Invoice : BaseEntity
{
    public string InvoiceNo { get; set; } = string.Empty;

    public int DeliveryId { get; set; }

    public Delivery? Delivery { get; set; }

    public int SoId { get; set; }

    public SalesOrder? So { get; set; }

    public int CustomerId { get; set; }

    public Customer? Customer { get; set; }

    public DateTime Date { get; set; }

    public DateTime DueDate { get; set; }

    public decimal SubTotal { get; set; }

    public decimal TaxTotal { get; set; }

    public decimal Total { get; set; }

    /// <summary>Total in the invoice's currency (equals <see cref="Total"/> when CurrencyCode is PKR).</summary>
    public decimal TotalFc { get; set; }

    public TradeScope OrderScope { get; set; } = TradeScope.National;

    public string Country { get; set; } = "Pakistan";

    public string CurrencyCode { get; set; } = "PKR";

    public decimal PaidAmount { get; set; }

    public InvoiceStatus Status { get; set; } = InvoiceStatus.Unpaid;

    public string? Remarks { get; set; }

    public DateTime? PostedAtUtc { get; set; }

    public ICollection<InvoiceLine> Lines { get; set; } = new List<InvoiceLine>();
}
